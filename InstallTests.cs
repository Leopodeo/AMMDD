using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using MissionModChecker;

public static class InstallTests {
    public static string Run() {
        int n=0;
        Action<bool> check=ok=>{if(!ok)throw new Exception("Install check "+(n+1)+" failed"); n++;};
        Action<Action> fails=action=>{
            bool rejected=false;
            try {action();}
            catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is InvalidDataException || e is Newtonsoft.Json.JsonException) {rejected=true;}
            check(rejected);
        };
        var dir=Path.Combine(Path.GetTempPath(),"ammdd-tests-"+Guid.NewGuid().ToString("N"));
        var plugins=Path.Combine(dir,"plugins");
        var warnings=new List<string>();
        Func<ReviewedInstall> newBatch=()=>new ReviewedInstall(plugins,warnings.Add);
        Func<string,string> target=rel=>ReviewedInstall.Target(plugins,rel);
        string nowFile=Path.Combine(dir,"config","InstallAndPlay.json");
        var utc=DateTime.UtcNow;
        Directory.CreateDirectory(dir);
        try {
            string mission=Path.Combine(dir,"m.json"),manifest=Path.Combine(dir,"m.required-mods.json");
            File.WriteAllText(mission,"mission");
            File.WriteAllText(manifest,"requirements");
            var ticket=MissionResume.Capture("local",null,mission,manifest);
            check(!File.Exists(nowFile));
            check(ticket.Identifies("local",null)&&!ticket.Identifies("local","23")&&!ticket.Identifies("different",null));
            ticket.Save(nowFile,utc);
            fails(()=>ticket.Save(nowFile,utc));
            var again=MissionResume.Take(nowFile,utc.AddMinutes(9));
            check(again.Key=="local"&&again.Workshop==null&&!File.Exists(nowFile));
            again.VerifyFiles(mission,manifest);
            check(MissionResume.Take(nowFile,utc)==null);
            File.WriteAllText(mission,"changed");
            fails(()=>again.VerifyFiles(mission,manifest));
            File.WriteAllText(mission,"mission");
            File.WriteAllText(manifest,"changed");
            fails(()=>again.VerifyFiles(mission,manifest));
            fails(()=>again.VerifyFiles(mission,null));
            ticket.Save(nowFile,utc);
            fails(()=>MissionResume.Take(nowFile,utc.AddMinutes(11)));
            check(!File.Exists(nowFile));
            var workshop=MissionResume.Capture("resolved","42",mission,null);
            workshop.Save(nowFile,utc);
            var ws=MissionResume.Take(nowFile,utc);
            check(ws.Identifies("relocated","42")&&!ws.Identifies("resolved","41")&&!ws.Identifies("resolved",null));
            ws.VerifyFiles(mission,null);
            fails(()=>ws.VerifyFiles(mission,manifest));
            fails(()=>MissionResume.Capture(null,"0",mission,null).Save(nowFile,utc));
            foreach(string bad in new[]{"{}",new string('x',4097),"{\"Key\":\"1\",\"Key\":\"2\"}","[]"}){
                File.WriteAllText(nowFile,bad);
                fails(()=>MissionResume.Take(nowFile,utc));
                check(!File.Exists(nowFile));
            }
            foreach(string bad in new[]{"../bad.dll","Mods/../bad.dll","/absolute","bad:stream",@"..\plugins-other\a.dll"})
                fails(()=>target(bad));
            check(target("MissionModChecker/MissionModChecker.dll").StartsWith(plugins+Path.DirectorySeparatorChar));
            check(target("NOInfantry/MissionModChecker/MissionModChecker.dll").StartsWith(plugins+Path.DirectorySeparatorChar));
            string stage=Path.Combine(dir,"verified.stage");
            File.WriteAllText(stage,"sample data");
            var ordinary=new Dictionary<string,string>{{"sample/clip.ogg",stage}};
            string clip=target("sample/clip.ogg");
            var a=newBatch();
            a.Review(ordinary,null,null);
            check(!File.Exists(clip));
            File.WriteAllText(stage,"changed after review");
            fails(()=>a.Commit(()=>{}));
            check(!File.Exists(clip));
            File.WriteAllText(stage,"sample data");
            fails(()=>a.Commit(()=>{throw new IOException("post-install validation");}));
            check(!File.Exists(clip));
            a.Commit(()=>{});
            check(File.ReadAllText(clip)=="sample data");
            var keep=newBatch();
            keep.Review(ordinary,null,null);
            keep.Commit(()=>{});
            File.WriteAllText(clip,"player file");
            fails(()=>newBatch().Review(ordinary,null,null));
            check(File.ReadAllText(clip)=="player file");
            fails(()=>newBatch().Review(ordinary,"sample/clip.ogg",null));
            fails(()=>newBatch().Review(ordinary,null,"sample/clip.ogg"));
            var update=KnownUpgrade.Dll("editor");
            var dest=target(update);
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            File.WriteAllText(dest,"old");
            var files=new Dictionary<string,string>{{update,stage}};
            File.WriteAllText(dest+".ammdd-next","pending");
            fails(()=>newBatch().Review(files,update,null));
            File.Delete(dest+".ammdd-next");
            var batch=newBatch();
            batch.Review(files,update,null);
            File.WriteAllText(dest,"player edit");
            fails(()=>batch.Commit(()=>{}));
            check(File.ReadAllText(dest)=="player edit");
            File.WriteAllText(dest,"old");
            fails(()=>batch.Commit(()=>{throw new IOException("check rollback");}));
            check(File.ReadAllText(dest)=="old");
            if(Path.DirectorySeparatorChar=='\\'){
                using(File.Open(dest,FileMode.Open,FileAccess.Read,FileShare.Read))
                    fails(()=>batch.Commit(()=>{}));
                check(File.ReadAllText(dest)=="old");
            }
            batch.Commit(()=>{});
            check(File.ReadAllText(dest)=="sample data");
            check(File.ReadAllText(Directory.GetFiles(Path.GetDirectoryName(dest),"*.bak").Single())=="old");
            check(warnings.Count==0);
            string receipt="sample/"+AudioPackage.Receipt;
            File.WriteAllText(target(receipt),"old receipt");
            var audio=newBatch();
            audio.Review(new Dictionary<string,string>{{receipt,stage}},null,receipt);
            fails(()=>audio.Commit(()=>{throw new IOException("bad receipt");}));
            check(File.ReadAllText(target(receipt))=="old receipt");
            audio.Commit(()=>{});
            check(File.ReadAllText(target(receipt))=="sample data");
            check(!Directory.EnumerateFiles(plugins,"*.stage",SearchOption.AllDirectories).Any());

            var url="https://github.com/Leopodeo/NOInfantry/releases";
            var zipLink=url+"/download/v1/NOInfantry.zip";
            var j1=new JObject {["browser_download_url"]=zipLink,["digest"]="sha256:"+new string('a',64)};
            var j2=new JObject {["browser_download_url"]=url+"/download/v1/NOInfantry-Complete.zip",["digest"]=j1["digest"]};
            Func<string> resolve=()=>StandardPackage.ReleaseAsset(url,new JObject{["assets"]=new JArray(j1,j2)}.ToString(),out var _);
            check(resolve()==zipLink);
            j2["digest"]="sha256:"+new string('b',64);
            fails(()=>resolve());
            var inf=new Requirement{id="leo.no.infantry"};
            foreach(string name in new[]{"NOInfantry/Test.EXE","Extra/tool.exe","NOInfantry/Other/file.bin.gz","NOInfantry/Other/metadata.tsv","NOInfantry/tool.cmd"}){
                var path=Path.Combine(dir,Guid.NewGuid().ToString("N")+".zip");
                using(var data=File.Create(path))using(var z=new ZipArchive(data,ZipArchiveMode.Create)){
                    z.CreateEntry(name);
                    z.CreateEntry("NOInfantry/NOInfantry.dll");
                }
                fails(()=>StandardPackage.Stage(path,zipLink,dir,inf,out var _));
            }
            return n+" install, rollback, package selection and one-time resume checks passed.";
        }finally{Directory.Delete(dir,true);}
    }

    public static string StageInfantry(string archive,string version){
        var dir=Path.Combine(Path.GetTempPath(),"ammdd-complete-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try{
            var expected=new Requirement{id="leo.no.infantry",minVersion=version};
            var staged=StandardPackage.Stage(archive,"https://github.com/Leopodeo/NOInfantry/releases/download/v1/NOInfantry.zip",
                dir,expected,out Version found);
            if(found.ToString()!=version || !staged.ContainsKey("NOInfantry/NOInfantry.dll")||
               staged.Keys.Any(k=>k.Contains("MissionModChecker"))||staged.Keys.Count(k=>k.EndsWith(".dll"))!=1 ||
               staged.Keys.Count(k=>k.EndsWith(".bin.gz"))!=21 ||
               (new Version(version)>=new Version("0.9.22")&&!staged.ContainsKey("NOInfantry/Audio/Cast/cast.tsv")))
                throw new Exception("Unexpected infantry install contents.");
            return "Reviewed "+staged.Count+" files for NOInfantry "+found+" with no second AMMDD.";
        }finally{Directory.Delete(dir,true);}
    }
}
