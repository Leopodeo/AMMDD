using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace MissionModChecker {
// One player-reviewed transaction. Ordinary plugin files are create-only.
// A receipt is replaceable; a DLL is replaceable only for a pinned, strictly
// newer package already checked against the exact loaded plugin path.
internal sealed class ReviewedInstall {
    sealed class Entry {
        internal string Relative, Staged, Hash, Previous;
        internal bool Receipt, Upgrade;
    }
    readonly string root;
    readonly Action<string> warn;
    readonly Dictionary<string,Entry> files=new Dictionary<string,Entry>(StringComparer.OrdinalIgnoreCase);
    internal ReviewedInstall(string pluginRoot,Action<string> warning) {
        root=pluginRoot;
        warn=warning;
    }

    internal static string Target(string pluginRoot,string relative) {
        var baseDir=Path.GetFullPath(pluginRoot).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar;
        if(String.IsNullOrEmpty(relative)||Path.IsPathRooted(relative)||relative.Contains(":")||
            relative.Replace('\\','/').Split('/').Any(s=>s.Length==0||s=="."||s==".."))
            throw new InvalidDataException("Unexpected package path.");
        var file=Path.GetFullPath(Path.Combine(baseDir,relative));
        if(!file.StartsWith(baseDir,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Unexpected package path.");
        for(var p=file;!String.IsNullOrEmpty(p);p=Path.GetDirectoryName(p))
            if((File.Exists(p)||Directory.Exists(p)) && (File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("Automatic installation does not follow linked folders.");
        return file;
    }
    string Target(string relative) => Target(root,relative);
    static string Existing(string path) => File.Exists(path)?AudioPackage.Hash(path):null;

    internal void Review(IDictionary<string,string> staged, string upgrade, string receipt) {
        if(upgrade!=null&&(KnownUpgrade.Code(upgrade)==null || !staged.ContainsKey(upgrade)))
            throw new InvalidDataException("Not a supported in-place update.");
        if(receipt!=null&&(!receipt.EndsWith("/"+AudioPackage.Receipt,StringComparison.Ordinal)||!staged.ContainsKey(receipt)))
            throw new InvalidDataException("Invalid audio receipt.");
        var pending=new List<Entry>();
        foreach(var pair in staged) {
            var output=Target(pair.Key);
            var e=new Entry {Relative=pair.Key,Staged=pair.Value,Hash=AudioPackage.Hash(pair.Value),
                Previous=Existing(output),Receipt=pair.Key==receipt,Upgrade=pair.Key==upgrade};
            if(files.TryGetValue(pair.Key,out var old)){
                if(old.Hash!=e.Hash||old.Upgrade!=e.Upgrade||old.Receipt!=e.Receipt)
                    throw new IOException("Two packages disagree about "+pair.Key);
                continue;
            }
            if(e.Upgrade && (e.Previous==null || File.Exists(output+".ammdd-next")))
                throw new IOException("Installed copy changed or an old update is pending. Update manually.");
            if(e.Previous!=null&&e.Previous!=e.Hash&&!e.Upgrade&&!e.Receipt)
                throw new IOException("Existing file differs. Preserved "+pair.Key);
            pending.Add(e);
        }
        foreach(var e in pending)files.Add(e.Relative,e);
    }

    void Check(Entry e) {
        if(Existing(Target(e.Relative))!=e.Previous || AudioPackage.Hash(e.Staged)!=e.Hash)
            throw new IOException("Files changed since review. Check "+e.Relative+" and retry.");
    }

    internal void Commit(Action verify) {
        var added=new List<Entry>();
        var replaced=new List<KeyValuePair<Entry,string>>();
        bool complete=false;
        try {
            foreach(var e in files.Values)Check(e);
            // Do locked-file checks first. Receipts commit last, after their clips.
            foreach(var e in files.Values.OrderBy(e=>e.Upgrade?0:e.Receipt?2:1)){
                if(e.Previous==e.Hash)continue;
                string output=Target(e.Relative);
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                var temp=output+"."+Guid.NewGuid().ToString("N")+".stage";
                try {
                    File.Copy(e.Staged,temp);
                    if(AudioPackage.Hash(temp)!=e.Hash||Existing(Target(e.Relative))!=e.Previous)
                        throw new IOException("Package or destination changed. Review the download again.");
                    if(e.Previous==null){
                        File.Move(temp,output);
                        added.Add(e);
                    } else {
                        // Never write to the contents of a mapped DLL. Request a normal,
                        // same-volume atomic replacement. Respect all sharing restrictions.
                        var backup=output+".ammdd-"+Guid.NewGuid().ToString("N")+".bak";
                        try { File.Replace(temp,output,backup); }
                        catch(Exception ex) when(e.Upgrade && (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException)){
                            throw new IOException("Cannot replace "+Path.GetFileName(output)+". Close the game and update that mod manually.",ex);
                        }
                        replaced.Add(new KeyValuePair<Entry,string>(e,backup));
                    }
                } finally { if(File.Exists(temp))File.Delete(temp); }
            }
            verify();
            complete=true;
        } finally {
            if(!complete)foreach(var e in added)try{
                var path=Target(e.Relative);
                if(Existing(path)==e.Hash)File.Delete(path);
                else warn("Preserved changed file "+path);
            } catch(Exception ex){warn(ex.Message);}
            for(int i=replaced.Count-1;i>=0;i--){
                var e=replaced[i].Key;
                var backup=replaced[i].Value;
                try {
                    if(complete){
                        if(e.Receipt)File.Delete(backup); // keep original plugin DLL backups
                    } else {
                        var output=Target(e.Relative);
                        if(Existing(output)==e.Hash&&Existing(backup)==e.Previous)File.Replace(backup,output,null);
                        else warn("Files changed during rollback. Original retained at "+backup);
                    }
                } catch(Exception ex){warn("Original retained at "+backup+". "+ex.Message);}
            }
        }
    }
}
}
