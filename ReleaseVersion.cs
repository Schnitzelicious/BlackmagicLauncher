using System.Text.RegularExpressions;
namespace BlackmagicLauncher;
internal static class ReleaseVersion {
 internal static string Display(Version? v)=>v==null?"unbekannt":v.Build>0?v.ToString(3):v.ToString(2);
 internal static string Display(Release r){
 // The public version label comes from Blackmagic's download title, not the API build counter.
 var m=Regex.Match(r.Title,@"(?<![\d.])"+r.Version.Major+@"\."+r.Version.Minor+@"(?:\.\d+){0,2}(?![\d.])");
 if(m.Success&&Version.TryParse(m.Value,out var v)&&v.Major==r.Version.Major&&v.Minor==r.Version.Minor&&Math.Max(0,v.Build)==Math.Max(0,r.Version.Build)&&(v.Revision<0||v.Revision==r.Version.Revision))return m.Value;
 return Display(r.Version);
 }
 internal static string DisplayInstalled(Version v,IEnumerable<Release> offered){
 var r=offered.Where(x=>x.Beta==255&&Compare(x.Version,v)==0).OrderByDescending(x=>x.Version).ThenByDescending(x=>x.Date).FirstOrDefault();
 return r==null?Display(v):Display(r);
 }
 internal static string Label(Release r)=>Display(r)+(r.Beta==255?"":" Beta "+r.Beta);
 internal static string Label(Release r,IEnumerable<Release> offered)=>offered.Count(x=>Label(x)==Label(r))>1?Label(r)+" · Build "+Math.Max(0,r.Version.Revision):Label(r);
 // Pairwise comparison only; use raw Version for sorting release history.
 internal static int Compare(Version a,Version b){
 int cmp=new Version(a.Major,a.Minor,Math.Max(0,a.Build)).CompareTo(new Version(b.Major,b.Minor,Math.Max(0,b.Build)));
 return cmp!=0?cmp:a.Revision>0&&b.Revision>0?a.Revision.CompareTo(b.Revision):0;
 }
}
