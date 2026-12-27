using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MissionModChecker {
// Same on-disk fields as 0.6.11. The ticket identifies one offline mission.
// It never stores code, a command line, an installation target or a download URL.
internal sealed class MissionResume {
    public string Key, Workshop, MissionHash, ManifestHash;
    public long ExpiresUtc;
    internal const int Minutes=10;
    const int ByteLimit=4096;

    internal static MissionResume Capture(string key,string workshop,string mission,string manifest) {
        return new MissionResume{
            Key=key, Workshop=workshop, MissionHash=AudioPackage.Hash(mission),
            ManifestHash=manifest==null?null:AudioPackage.Hash(manifest)
        };
    }

    internal bool Identifies(string key, string workshop) {
        // Workshop resolves a key to a local path, which can change between launches.
        // Match the subscription first, then require exactly the same bytes.
        return Workshop==null ? workshop==null && Key==key : Workshop==workshop;
    }

    internal void VerifyFiles(string mission,string manifest) {
        if(string.IsNullOrEmpty(mission) || MissionHash!=AudioPackage.Hash(mission) ||
           ManifestHash!=(manifest==null?null:AudioPackage.Hash(manifest)))
            throw new IOException("Mission or requirements changed. Select the mission again.");
    }

    void Validate(long now) {
        ulong id;
        if((Workshop==null ? String.IsNullOrWhiteSpace(Key) :
           !UInt64.TryParse(Workshop,out id)||id==0) ||
           !Manifest.ValidHash(MissionHash) || (ManifestHash!=null && !Manifest.ValidHash(ManifestHash)))
            throw new InvalidDataException("Invalid mission resume data.");
        if(ExpiresUtc<=now || ExpiresUtc-now>TimeSpan.FromMinutes(Minutes).Ticks)
            throw new InvalidDataException("Resume window expired. Select the mission again.");
    }

    internal void Save(string path,DateTime utc) {
        ExpiresUtc=utc.AddMinutes(Minutes).Ticks;
        Validate(utc.Ticks);
        byte[] bytes=Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(this));
        if(bytes.Length>ByteLimit)throw new IOException("The mission key is too long to save.");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var staging=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            using(var f=new FileStream(staging,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                f.Write(bytes,0,bytes.Length);
            File.Move(staging,path);  // Never overwrite another instance's ticket.
        } finally { if(File.Exists(staging))File.Delete(staging); }
    }

    internal static MissionResume Take(string path,DateTime utc) {
        if(!File.Exists(path))return null;
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("Cannot read a linked resume file.");
        // Claim once before any game action, including a failed load or a second launch.
        string claimed=path+"."+Guid.NewGuid().ToString("N")+".read";
        File.Move(path,claimed);
        try {
            using(var stream=File.OpenRead(claimed))
            using(var reader=new StreamReader(stream,new UTF8Encoding(false,true)))
            using(var json=new JsonTextReader(reader){MaxDepth=2,DateParseHandling=DateParseHandling.None}){
                if(stream.Length>ByteLimit)throw new InvalidDataException("The resume file is too large.");
                var data=JObject.Load(json,new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});
                if(json.Read()||data["ExpiresUtc"]?.Type!=JTokenType.Integer)
                    throw new InvalidDataException("Invalid resume file.");
                var ticket=new MissionResume{ Key=(string)data["Key"], Workshop=(string)data["Workshop"],
                    MissionHash=(string)data["MissionHash"], ManifestHash=(string)data["ManifestHash"],
                    ExpiresUtc=(long)data["ExpiresUtc"] };
                ticket.Validate(utc.Ticks);
                return ticket;
            }
        } finally { File.Delete(claimed); }
    }
}
}
