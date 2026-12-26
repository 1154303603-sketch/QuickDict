using System.Reflection;
using System.Text.RegularExpressions;
using System.IO;

[assembly: AssemblyTitle("QuickDict")]
[assembly: AssemblyProduct("QuickDict")]
[assembly: AssemblyVersion(QuickDict.Release.Numeric)]
[assembly: AssemblyFileVersion(QuickDict.Release.Numeric)]
[assembly: AssemblyInformationalVersion(QuickDict.Release.Version)]

namespace QuickDict {
    static class Release {
        public const string Numeric="1.8.0";
        public const string Version=Numeric; // For a hotfix use Numeric + "-fix1".
    }

    // Compare the entire numeric version first. A fix belongs only to its base.
    struct ReleaseNumber : System.IComparable<ReleaseNumber> {
        System.Version core;
        int fix;
        public int CompareTo(ReleaseNumber other) {
            int result=core.CompareTo(other.core);
            return result!=0?result:fix.CompareTo(other.fix);
        }
        internal static bool TryParse(string text,out ReleaseNumber result) {
            result=new ReleaseNumber();
            var match=Regex.Match(text??"", @"\A([0-9]+(?:\.[0-9]+){1,3})(?:-fix([1-9][0-9]*))?\z");
            System.Version v;
            if(!match.Success || !System.Version.TryParse(match.Groups[1].Value,out v) ||
                (match.Groups[2].Success && !int.TryParse(match.Groups[2].Value,out result.fix))) return false;
            result.core=new System.Version(v.Major,v.Minor,System.Math.Max(0,v.Build),System.Math.Max(0,v.Revision));
            return true;
        }
        internal static ReleaseNumber Parse(string text) {
            ReleaseNumber result;
            if(!TryParse(text,out result)) throw new InvalidDataException("版本标签格式错误");
            return result;
        }
        internal static bool IsUpgrade(string target,string current) {
            return Parse(target).CompareTo(Parse(current))>0;
        }
    }
}
