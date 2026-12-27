
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using NuclearOption.SavedMission;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.Networking;

namespace MissionModChecker {
public sealed partial class Checker {
    MissionResume pendingResume, startupResume;
    readonly HashSet<string> installedThisSession=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    static string ResumePath => Path.Combine(Paths.ConfigPath,"MissionModChecker","InstallAndPlay.json");
    MissionKey playKey;
    bool installing, resumeStopped, editorAudioRepair;
    int downloadIndex, downloadCount;
    float downloadFraction=-1;
    string failedDownload;
    bool retryDownload,cancelInstall,reviewReady,approveInstall,skipDownload;
    readonly HashSet<string> verifiedDownloads=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    string NicePackage(string id) => missing?.FirstOrDefault(m=>m.id==id)?.name??id;
    readonly Dictionary<string,string> inspected=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,string> manual=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    float resumeStarted=-1f, nextResumeCheck;
    static string SafeTarget(string relative) => ReviewedInstall.Target(Paths.PluginPath,relative);
    static string Digest(string path) => AudioPackage.Hash(path);
    void OfferInstall(MissionPicker picker,MissionKey key) {
        playKey=default(MissionKey);
        if(installing || GameManager.gameState!=GameState.Menu) return;
        var menu=UnityEngine.Object.FindFirstObjectByType<SinglePlayerMenu>();
        if(menu==null || !ReferenceEquals(AccessTools.Field(typeof(SinglePlayerMenu),"picker")?.GetValue(menu),picker)) return;
        if(key.WorkshopId.HasValue || ReferenceEquals(key.Group,MissionGroup.User)) playKey=key;
    }
    static string AudioRoot(Requirement m,string stagedEditorDir=null) {
        string relative=stagedEditorDir;
        if(Chainloader.PluginInfos.TryGetValue(MissionRequirementProbe.EditorId,out PluginInfo p)&&p.Instance!=null){
            string root=Path.GetFullPath(Paths.PluginPath).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
            string dll=Path.GetFullPath(p.Location);
            if(!dll.StartsWith(root,StringComparison.OrdinalIgnoreCase))return null;
            relative=Path.GetDirectoryName(dll.Substring(root.Length));
        }
        if(relative==null)return null;
        return Path.Combine(relative,"Packs",m.audioPack).Replace('\\','/');
    }
    static bool AudioInstalled(Requirement m) {
        var root=AudioRoot(m);
        return root!=null&&AudioPackage.Installed(m,root,SafeTarget);
    }
    string SourceFor(Requirement m)=>KnownUpgrade.Source(m.id,!String.IsNullOrEmpty(m.url)?m.url:nomm?.SafeDownload(m),m.minVersion);
    static string LoadedUpgradePath(Requirement m,string url) {
        string relative=KnownUpgrade.Path(m.id,url);
        if(relative==null || !Chainloader.PluginInfos.TryGetValue(m.id,out PluginInfo p) ||
           p.Instance==null || Manifest.meets(p.Metadata.Version,m.minVersion))return null;
        return String.Equals(Path.GetFullPath(p.Location),SafeTarget(relative),StringComparison.OrdinalIgnoreCase)?relative:null;
    }
    List<Requirement> InstallPlan() {
        if(!playKey.IsValid()||missing==null||missing.Count==0)return null;
        var list=missing.Where(m=>!installedThisSession.Contains(m.id)&&StandardPackage.Kind(SourceFor(m))!=null&&(m.IsAudio||!Chainloader.PluginInfos.ContainsKey(m.id)||LoadedUpgradePath(m,SourceFor(m))!=null)).OrderBy(m=>m.IsAudio?1:0).ToList();
        return list.Count==0?null:list;
    }
    void StartInstall() {
        var plan=InstallPlan();
        if(installing||plan==null)return;
        verifiedDownloads.Clear();inspected.Clear();manual.Clear();
        foreach(var m in missing.Where(m=>!plan.Contains(m))){
            manual[m.id]=installedThisSession.Contains(m.id)?"Restart to load this mod.":Chainloader.PluginInfos.ContainsKey(m.id)?"Installed copy needs a manual update":"Use the download page for this package";
        }
        failedDownload=null;retryDownload=cancelInstall=reviewReady=approveInstall=skipDownload=false;
        pendingResume=null; downloadCount=plan.Count; downloadIndex=0; downloadFraction=-1; installing=true;
        notice="Inspecting downloads. Nothing will install until you approve."; playerReady=false;
        StartCoroutine(ReportInstall(InstallAndPlay(playKey,plan)));
    }
    IEnumerator InstallAndPlay(MissionKey key,List<Requirement> plan) {
        var dir=Path.Combine(Paths.ConfigPath,"MissionModChecker","stage-"+System.Guid.NewGuid().ToString("N"));
        var batch=new ReviewedInstall(Paths.PluginPath,message=>Logger.LogWarning(message));
        var originalState=GameManager.gameState;
        bool success=false;
        string stagedEditorDir=null;
        try {
            Directory.CreateDirectory(dir);
            var ticket=MissionResume.Capture(key.Key,key.WorkshopId?.ToString(),JsonPath(key),ReadPath(key));
            foreach(var p in plan){
                downloadIndex++; downloadFraction=-1;
                notice="Inspecting "+p.name+"."; playerReady=false;
                string url=SourceFor(p), expectedHash=p.IsAudio?p.sha256.ToLowerInvariant():null, issue=null;
                string upgrade=LoadedUpgradePath(p,url);
                if(upgrade!=null||!p.IsAudio)expectedHash=KnownUpgrade.ArchiveHash(p.id,url)??expectedHash;
                string audioRoot=p.IsAudio?AudioRoot(p,stagedEditorDir):null;
                if(p.IsAudio && audioRoot==null){manual[p.id]="Install NO Editor Tools before this audio pack.";continue;}
                string download=Path.Combine(dir,p.id+".download");
                var kind=StandardPackage.Kind(url);
                if(kind=="tag"||kind=="latest"){
                    string metadata=Path.Combine(dir,p.id+".release");
                    bool ok=false;
                    using(var request=UnityWebRequest.Get(StandardPackage.Api(url))){
                        request.SetRequestHeader("Accept","application/vnd.github+json");
                        request.SetRequestHeader("User-Agent","AMMDD-NuclearOption");
                        request.downloadHandler=new DownloadHandlerFile(metadata);
                        request.timeout=25;request.redirectLimit=0;
                        var op=request.SendWebRequest();
                        while(!op.isDone){if(request.downloadedBytes>1024UL*1024){request.Abort();break;}yield return null;}
                        ok=request.result==UnityWebRequest.Result.Success;
                    }
                    try {
                        if(!ok||new FileInfo(metadata).Length>1024L*1024)throw new IOException("Could not read the public release.");
                        url=StandardPackage.ReleaseAsset(url,File.ReadAllText(metadata),out expectedHash);
                    } catch(Exception e){issue=e.Message;}
                }
                if(issue==null){
                    while(true){
                        bool ok;
                        if(File.Exists(download))File.Delete(download);
                        using(var request=UnityWebRequest.Get(url)){
                            request.downloadHandler=new DownloadHandlerFile(download);
                            request.timeout=90;request.redirectLimit=3;
                            var op=request.SendWebRequest();
                            while(!op.isDone){
                                downloadFraction=request.downloadProgress>0?request.downloadProgress:-1f;
                                if(request.downloadedBytes>(ulong)StandardPackage.MaxBytes){request.Abort();break;}
                                yield return null;
                            }
                            ok=request.result==UnityWebRequest.Result.Success;
                        }
                        if(ok)break;
                        failedDownload=p.id;retryDownload=false;downloadFraction=-1;
                        notice="Could not download "+p.name+". Retry or skip it.";playerReady=false;
                        while(!retryDownload&&!cancelInstall&&!skipDownload)yield return null;
                        failedDownload=null;playerReady=false;
                        if(cancelInstall)yield break;
                        if(skipDownload){skipDownload=false;issue="Download failed. Install manually.";break;}
                    }
                }
                if(issue==null)try{
                    if(new FileInfo(download).Length>StandardPackage.MaxBytes)throw new InvalidDataException("Download is too large.");
                    var digest=Digest(download);
                    if(expectedHash!=null&&digest!=expectedHash)throw new InvalidDataException("Release checksum did not match.");
                    Version version=null;
                    var staged=p.IsAudio?AudioPackage.Stage(download,dir,audioRoot,p):
                        StandardPackage.Stage(download,url,dir,p,out version);
                    if(upgrade!=null&&(!staged.ContainsKey(upgrade)||staged.Keys.Count(k=>k.EndsWith(".dll",StringComparison.OrdinalIgnoreCase))!=1||
                       !KnownUpgrade.Newer(version,Chainloader.PluginInfos[p.id].Metadata.Version)))
                        throw new IOException("The release does not provide a newer in-place replacement.");
                    string editorDir=null;
                    if(!p.IsAudio&&String.Equals(p.id,MissionRequirementProbe.EditorId,StringComparison.OrdinalIgnoreCase)){
                        var dll=staged.Keys.FirstOrDefault(k=>String.Equals(Path.GetFileName(k),"NOEditorTools.dll",StringComparison.OrdinalIgnoreCase));
                        if(dll!=null)editorDir=Path.GetDirectoryName(dll);
                    }
                    batch.Review(staged,upgrade,p.IsAudio?audioRoot+"/"+AudioPackage.Receipt:null);
                    if(editorDir!=null)stagedEditorDir=editorDir;
                    inspected[p.id]=(p.IsAudio?"Audio only":upgrade==null?"Version "+version:"Upgrade "+Chainloader.PluginInfos[p.id].Metadata.Version+" → "+version)+"  /  "+url+"\nSHA-256: "+digest;
                    verifiedDownloads.Add(p.id);
                }catch(Exception e){issue=e.Message;}
                if(issue!=null)manual[p.id]=issue;
            }
            if(verifiedDownloads.Count==0){notice="Nothing could be installed automatically. See the reasons beside each mod.";yield break;}
            reviewReady=true;playerReady=false;
            notice=manual.Count==0?"Only install downloads you trust. Audio packs contain no plugins.":
                "Some mods need manual setup. You can install the ready packages now.";
            while(!approveInstall&&!cancelInstall)yield return null;
            reviewReady=false;playerReady=false;
            if(cancelInstall){notice="No mods were installed.";yield break;}
            if(GameManager.gameState!=originalState)
                throw new InvalidOperationException("The game state changed. Reopen this mission.");
            ticket.VerifyFiles(JsonPath(key),ReadPath(key));
            var approved=plan.Where(p=>verifiedDownloads.Contains(p.id)).ToArray();
            bool audioOnly=approved.All(p=>p.IsAudio);
            batch.Commit(()=>{
                // A newly installed editor has no live plugin yet. Its packs are
                // checked again through Check() before a resumed mission starts.
                if(audioOnly && approved.Any(p=>!AudioInstalled(p)))
                    throw new IOException("The installed audio did not pass verification.");
            });
            success=true;
            foreach(var p in approved)if(!p.IsAudio)installedThisSession.Add(p.id);
            if(audioOnly){
                missing.RemoveAll(p=>verifiedDownloads.Contains(p.id));
                notice=manual.Count==0?"Audio installed. Reopen this mission to play. No restart needed.":
                    "Audio installed. Check the remaining requirements.";
            } else if(manual.Count!=0){
                notice="Ready mods installed. Finish the remaining steps manually, then restart.";
            } else {
                // Commit first. A failed or declined restart must not undo an approved installation.
                pendingResume=ticket;
                notice="Press Play in Steam within "+MissionResume.Minutes+" minutes after quitting. AMMDD will check and start this mission.";
            }
        } finally {
            installing=false;failedDownload=null;reviewReady=false;playerReady=false;
            if(!success)verifiedDownloads.Clear();
            try{if(Directory.Exists(dir))Directory.Delete(dir,true);}catch(Exception e){Logger.LogWarning(e.Message);}
        }
    }

    void QuitForResume() {
        if(pendingResume==null||installing||!visible||author)return;
        try {
            if(GameManager.gameState!=GameState.Menu||!playKey.IsValid())
                throw new IOException("Return to the mission picker to continue.");
            pendingResume.VerifyFiles(JsonPath(playKey),ReadPath(playKey));
            pendingResume.Save(ResumePath,DateTime.UtcNow);
        } catch(Exception e) {
            notice="Mods installed. Resume unavailable. "+e.Message;
            Logger.LogWarning(notice);
            return;
        }
        // Never let this session consume its own ticket, even if shutdown is delayed.
        resumeStopped=true;
        pendingResume=null;
        ClosePanel();
        Application.Quit();
    }

    void SafeInstallUpdate() {
        if(resumeStopped||installing||Time.realtimeSinceStartup<nextResumeCheck)return;
        nextResumeCheck=Time.realtimeSinceStartup+1f;
        if(startupResume==null&&!File.Exists(ResumePath)){resumeStopped=true;return;}
        if(GameManager.gameState!=GameState.Menu)return;
        var main=UnityEngine.Object.FindFirstObjectByType<MainMenu>();
        if(main==null||Convert.ToInt32(AccessTools.Property(typeof(MainMenu),"State")?.GetValue(null,null))!=2)return;
        try {
            if(startupResume==null){
                startupResume=MissionResume.Take(ResumePath,DateTime.UtcNow);
                if(startupResume==null){resumeStopped=true;return;}
                resumeStarted=Time.realtimeSinceStartup;
            }
            // Never interrupt a player who has already opened the picker or joined a game.
            if(visible||UnityEngine.Object.FindFirstObjectByType<MissionPicker>()!=null){
                resumeStopped=true;
                Logger.LogInfo("Mission selection is already open. Automatic start cancelled.");
                return;
            }
            var ticket=startupResume;
            MissionGroup group=ticket.Workshop==null?(MissionGroup)MissionGroup.User:MissionGroup.Workshop;
            var key=group.GetMissions().FirstOrDefault(k=>ticket.Identifies(k.Key,k.WorkshopId?.ToString()));
            if(!key.IsValid()){
                if(Time.realtimeSinceStartup-resumeStarted<45f)return;
                throw new IOException("Mission unavailable. Select it from the mission picker.");
            }
            resumeStopped=true;
            key=ResolveWorkshopKey(key);
            ticket.VerifyFiles(JsonPath(key),ReadPath(key));
            if(!Check(key))return;
            Mission mission;string error;
            if(!key.TryLoad(out mission,out error))throw new IOException(error);
            MissionManager.SetMission(mission,false);
            NetworkManagerNuclearOption.i.StartHost(new HostOptions(SocketType.Offline,GameState.SinglePlayer,mission.MapKey));
        } catch(Exception e){
            resumeStopped=true;
            Logger.LogWarning("Mission resume stopped. "+e.Message);
            Show("Resume mission",null,"Automatic start stopped. "+e.Message);
        }
    }
    IEnumerator ReportInstall(IEnumerator job){
        using(job as IDisposable)while(true){
            bool more;object val;
            try{more=job.MoveNext();val=more?job.Current:null;}
            catch(Exception e){notice="Install stopped: "+e.Message;Logger.LogWarning(notice);yield break;}
            if(!more)yield break;
            yield return val;
        }
    }
}
}
