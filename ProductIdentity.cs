namespace BlackmagicLauncher;
static class ProductIdentity {
 // Match package identities, not substrings or a single exact display name.
 static string Key(string value)=>new string(value.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
 internal static string Family(string value){
 if(value is "mediaexpress")return value;
 if(value is "resolve" or "resolve-studio" or "braw" or "braw-player" or "braw-speed" or "camera")return value;
 var n=Key(System.Text.RegularExpressions.Regex.Replace(value.Trim(),@"\s+(?:v(?:ersion)?\s*)?\d+(?:\.\d+){1,3}(?:\s*\((?:x64|64-bit|x86|32-bit)\))?$","",System.Text.RegularExpressions.RegexOptions.IgnoreCase));if(n is "mediaexpress" or "blackmagicmediaexpress")return "mediaexpress";
 if(n.Contains("davinciresolve")&&!n.Contains("projectserver")&&!n.Contains("proxygenerator")&&!n.Contains("controlpanel")&&!n.Contains("keyboard")&&!n.Contains("raw"))return n.Contains("studio")?"resolve-studio":"resolve";
 if(n is "blackmagicatemswitcher" or "atemswitcherssetup" or "blackmagicatemswitcherssetup" or "atemsoftwarecontrolsetup" or "blackmagicatemsoftwarecontrolsetup" or "atem" or "atemswitcher" or "atemswitchers" or "atemsoftwarecontrol" or "atemsetup" or "blackmagicatemswitchers" or "blackmagicatemsoftwarecontrol" or "blackmagicatemsetup" or "switchers" or "blackmagicdesignatemswitchers" or "blackmagicdesignatemswitcher" or "blackmagicatemswitchers64bit" or "atemswitchers64bit")return "atem";
 if(n is "blackmagicdesign desktopvideo" or "blackmagicdesktopvideo64bit" or "desktopvideo" or "desktopvideosetup" or "blackmagicdesktopvideo" or "blackmagicdesktopvideosetup" or "decklink" or "desktopvideodriver")return "desktopvideo";
 if(n is "videoassist" or "videoassistsetup" or "blackmagicvideoassist" or "blackmagicvideoassistsetup")return "videoassist";
 if(n is "videohub" or "videohubsetup" or "blackmagicvideohub" or "blackmagicvideohubsetup" or "videohubcontrol" or "blackmagicvideohubcontrol")return "videohub";
 if(n is "hyperdeck" or "hyperdecksetup" or "blackmagichyperdeck" or "blackmagichyperdecksetup")return "hyperdeck";
 if(n is "blackmagicconverter" or "blackmagicconverterssetupwindows" or "converterutility" or "converters" or "blackmagicconverters" or "blackmagicconverterutility" or "blackmagicconvertersetup" or "convertersetup" or "converterssetup" or "blackmagicconverterssetup" or "convertersutility" or "blackmagicconvertersutility" or "miniconverterutility")return "converters";
 if(n is "blackmagiccamera" or "blackmagiccameras" or "blackmagiccamerasetup" or "camerasetup")return "camera";
 if(n is "smartview" or "smartviewsetup" or "smartviewutility" or "blackmagicsmartview" or "blackmagicsmartviewsetup" or "blackmagicsmartviewutility" or "smartviewandsmartscope" or "blackmagicsmartviewandsmartscope" or "smartscope" or "smartscopesetup")return "smartview";
 if(n is "multiview" or "multiviewsetup" or "multiviewutility" or "blackmagicmultiview" or "blackmagicmultiviewsetup" or "blackmagicmultiviewutility")return "multiview";
 if(n is "multibridge" or "multibridgesetup" or "multibridgeutility" or "blackmagicmultibridge" or "blackmagicmultibridgesetup" or "blackmagicmultibridgeutility")return "multibridge";
 if(n is "blackmagicraw" or "blackmagicrawsdk")return "braw";if(n=="blackmagicrawplayer")return "braw-player";if(n=="blackmagicrawspeedtest")return "braw-speed";if(n=="brawsdk")return "braw";
 return n;
 }
 public static Installed? Match(Release release,List<Installed> installed){var identity=Family(release.Product);if(new[]{"atem","desktopvideo","videoassist","videohub","hyperdeck","converters","camera","braw","braw-player","braw-speed","resolve","resolve-studio","smartview","multiview","multibridge"}.Contains(identity)){var match=Match(identity,installed);if(match!=null)return match;}return Match(MainWindow.TitleOf(release),installed);}
 static bool IsAtemPackageName(string name){var n=Key(System.Text.RegularExpressions.Regex.Replace(name,@"\s+(?:v(?:ersion)?\s*)?\d+(?:\.\d+){1,3}(?:\s*\((?:x64|64-bit|x86|32-bit)\))?$","",System.Text.RegularExpressions.RegexOptions.IgnoreCase));return n is "atem" or "atemswitchers" or "atemswitcher" or "blackmagicatemswitchers" or "blackmagicatemswitcher" or "blackmagicdesignatemswitchers" or "blackmagicatemswitchers64bit" or "switchers";}
 public static Installed? Match(string title,List<Installed> installed){
 var f=Family(title);if(f=="braw"){var player=Match("Blackmagic RAW Player",installed);var speed=Match("Blackmagic RAW Speed Test",installed);if(player==null&&speed==null)return installed.Where(x=>Family(x.Name)=="braw").OrderByDescending(x=>x.Version).FirstOrDefault();return new Installed("Blackmagic RAW",player?.Version is Version pv&&speed?.Version is Version sv?(pv<=sv?pv:sv):null,player?.Location??speed?.Location);}var candidates=installed.Where(x=>Family(x.Name)==f).ToList();
 // Resolve Free/Studio share a bundle on some releases; do not infer edition.
 if(candidates.Count==0)return null;
 // Prefer main bundle or package receipt over companion utilities; then known version.
 return candidates.OrderByDescending(x=>x.Location?.StartsWith("receipt:",StringComparison.Ordinal)==true)
 .ThenByDescending(x=>f=="atem"&&x.Version!=null&&IsAtemPackageName(x.Name))
 .ThenByDescending(x=>x.Version!=null).ThenByDescending(x=>x.Version).First();
 }

}
