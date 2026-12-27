using System;
using System.IO;
namespace MissionModChecker {
internal static class KnownUpgrade {
    const string Releases="https://github.com/Leopodeo/NOInfantry-playtest/releases/download/";
    internal const string EditorOld=Releases+"playtest-2026-12-09/NOEditorTools-v0.8.4.zip";
    internal const string EditorZip=Releases+"noeditortools-v0.8.5/NOEditorTools-v0.8.5.zip";
    internal const string InfantryZip=Releases+"playtest-2026-12-09/NOInfantry-v0.7.49.5.zip";
    internal static string Source(string id,string url,string minimum) {
        Version v;
        return id=="leo.nuclearoption.editortools"&&url==EditorOld&&
            (String.IsNullOrEmpty(minimum)||(Version.TryParse(minimum,out v)&&!Newer(v,new Version(0,8,5))))
            ?EditorZip:url;
    }
    static Version Normalize(Version v){return new Version(v.Major,v.Minor,Math.Max(0,v.Build),Math.Max(0,v.Revision));}
    internal static bool Newer(Version have,Version previous){return have!=null&&previous!=null&&Normalize(have).CompareTo(Normalize(previous))>0;}
    internal static string Path(string id,string url) {
        if(id=="leo.nuclearoption.editortools"&&url==EditorZip)return Dll("editor");
        if(id=="leo.no.infantry"&&url==InfantryZip)return Dll("infantry");
        return null;
    }
    internal static string ArchiveHash(string id,string url) {
        var path=Path(id,url);
        return path==null?null:Code(path)=="editor"?
            "051ecf98a25252aeF02f705ad976676d2c46b2f0f145b3231154f97288e9308b".ToLowerInvariant():
            "c0374ed025898cea44dc83ca4c4b6e17ba275f45b5e83fb6bdd955b2b0b768da";
    }
    internal static string Code(string path){return path==Dll("editor")?"editor":path==Dll("infantry")?"infantry":null;}
    internal static string Dll(string code){return code=="editor"?"NOEditorTools/NOEditorTools.dll":code=="infantry"?"NOInfantry/NOInfantry.dll":null;}
}
}
