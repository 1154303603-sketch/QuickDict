using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace QuickDict {
    // Normalise only on the detail page. Keep the source data and search indexes intact.
    static class Phonetics {
        static readonly Dictionary<string,string> Common=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
            {"a","ə, eɪ"},{"an","ən, æn"},{"the","ðə, ðiː"},{"about","əˈbaʊt"},
            {"hello","həˈləʊ"},{"go","ɡəʊ"},{"going","ˈɡəʊɪŋ"},{"again","əˈɡen, əˈɡeɪn"},
            {"apple","ˈæpəl"},{"apples","ˈæpəlz"},{"people","ˈpiːpəl"},{"little","ˈlɪtəl"},
            {"student","ˈstjuːdənt"},{"students","ˈstjuːdənts"},{"teachers","ˈtiːtʃəz"},
            {"english","ˈɪŋɡlɪʃ"},{"dictionary","ˈdɪkʃənəri"},{"water","ˈwɔːtə"},
            {"words","wɜːdz"},{"books","bʊks"},{"cats","kæts"},{"dogs","dɒɡz"},
            {"children","ˈtʃɪldrən"},{"playing","ˈpleɪɪŋ"},{"plays","pleɪz"},
            {"running","ˈrʌnɪŋ"},{"studied","ˈstʌdid"},{"wanted","ˈwɒntɪd"},
            {"others","ˈʌðəz"},{"including","ɪnˈkluːdɪŋ"},{"earlier","ˈɜːliə"},
            {"states","steɪts"},{"sales","seɪlz"},{"terms","tɜːmz"},{"theatre","ˈθɪətə"},
            {"works","wɜːks"},{"thanks","θæŋks"},{"significantly","sɪɡˈnɪfɪkəntli"},
            {"remaining","rɪˈmeɪnɪŋ"},{"planning","ˈplænɪŋ"},{"online","ˌɒnˈlaɪn"},
            {"emphasise","ˈemfəsaɪz"},{"where","weə"},{"good","ɡʊd"},{"could","kʊd"},
            {"should","ʃʊd"},{"beautiful","ˈbjuːtɪfəl"},{"afternoon","ˌɑːftəˈnuːn"}
        };
        public static string Display(Entry entry) {
            string value;
            if(Common.TryGetValue(entry.Word,out value)) return value;
            return Normalize(entry.Phonetic);
        }
        internal static string Normalize(string raw) {
            if(String.IsNullOrWhiteSpace(raw)) return "";
            string s=raw.Trim().Trim('/').Trim().Replace("(?@) ","")
                .Replace('\u04d9','ə').Replace('\u01dd','ə').Replace('\ue143','ɪ')
                .Replace('є','e').Replace('ε','ɛ').Replace('^','ɡ').Replace('g','ɡ')
                .Replace('\'','ˈ').Replace('ˊ','ˈ').Replace('’','ˈ').Replace(':','ː');
            if(s.Contains("\\")) s=Regex.Replace(s,@"\\+ː","ɜː");
            s=s.Replace("əː","ɜː").Replace("əu","əʊ").Replace("ɒi","ɔɪ");
            // Keep legacy hiatus and alternative-pronunciation separators intact.
            s=Regex.Replace(s,@"(^|\s),(?=\S)","$1ˌ");
            s=Regex.Replace(s,@"([aeɔ])i(?!ː)","$1ɪ");
            return Regex.Replace(s,@"au(?!ː)","aʊ");
        }
    }
}
