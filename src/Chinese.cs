using System;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Text.RegularExpressions;

namespace QuickDict {
    sealed partial class Lexicon {
        static readonly Regex Han=new Regex(@"[\u3400-\u9fff]+");
        static readonly Regex Tags=new Regex(@"\[[^\]]*\]|【[^】]*】|\([^)]*\)|（[^）]*）|<[^>]*>");
        static readonly Regex Padding=new Regex(@"^(?:我想表达|一个人|形容|表示|指的是|有点儿?|让人|令人|觉得|感到|心里|心情|特别|超级|十分|比较|极其|非常|有些|很)+|(?:用英语怎么说|的英文单词|的英文|英文怎么说|怎么说|的意思|的东西|的感觉|的样子|的人|的|地|了)$");
        readonly string folder;
        MemoryMappedFile reverse;
        MemoryMappedViewAccessor chinese;
        int grams;
        string[][] concepts;
        readonly Dictionary<string,string> everyday=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,int> extraIds=new Dictionary<string,int>();

        void LoadChinese() {
            if (chinese!=null) return;
            concepts=File.ReadAllLines(Path.Combine(folder,"concepts.txt"))
                .Where(line=>line.Trim().Length>0).Select(line=>line.Trim().Split(' ')).ToArray();
            foreach(var row in File.ReadLines(Path.Combine(folder,"senses.txt"))) {
                string[] fields=row.Split('=');
                if(fields.Length!=2) continue;
                string key=fields[0].ToLowerInvariant();
                int id=Lower(key);
                if (id==Count) continue;
                int pos=Offset(id);
                if (Read(ref pos)!=key) continue;
                everyday[key]=fields[1];
                extraIds[key]=id;
            }
            reverse=MapReadOnly(Path.Combine(folder,"chinese.qd"));
            var map=reverse.CreateViewAccessor(0,0,MemoryMappedFileAccess.Read);
            grams=map.ReadInt32(8);
            if(map.ReadInt32(0)!=0x3130485a || map.ReadInt32(4)!=Count || grams<1 ||
                12+8L*(grams+1)>map.Capacity) {
                map.Dispose();reverse.Dispose();throw new InvalidDataException();
            }
            chinese=map;
        }
        void Postings(uint gram,HashSet<int> ids) {
            int lo=0,hi=grams;
            while(lo<hi) {
                int mid=(lo+hi)/2;
                if(chinese.ReadUInt32(12+8*mid)<gram) lo=mid+1;
                else hi=mid;
            }
            int slot=12+8*lo;
            if(lo==grams || chinese.ReadUInt32(slot)!=gram) return;
            int end=chinese.ReadInt32(slot+12);
            for(int p=chinese.ReadInt32(slot+4);p<end;p+=4) ids.Add(chinese.ReadInt32(p));
        }

        // Retain the literal phrase, then add shorter variants and synonyms.
        // Prefer the longest matching clue so 不开心 doesn't also expand 开心.
        Dictionary<string,int> Expand(string raw) {
            var terms=new Dictionary<string,int>{{raw,0}};
            string plain=Padding.Replace(raw,"");
            if(plain.Length>0 && plain!=raw) terms[plain]=4;
            int longest=0;
            foreach(var group in concepts) foreach(var clue in group)
                if(raw.Contains(clue)) longest=Math.Max(longest,clue.Length);
            if(longest>=2) {
                foreach(var group in concepts) {
                    if(!group.Any(x=>x.Length==longest && raw.Contains(x))) continue;
                    for(int i=0;i<group.Length;i++) {
                        string variant=group[i];
                        if(!terms.ContainsKey(variant)) terms[variant]=6+Math.Min(i*2,10);
                    }
                }
            }
            return terms;
        }
        static int Similarity(string sense,string term) {
            if(sense==term) return 120;
            if(sense==term+"的" || sense==term+"地") return 118;
            if(sense.Contains(term)) return Math.Max(38,93-(sense.Length-term.Length)*6)
                -(sense.StartsWith("不") && !term.StartsWith("不")?45:0);
            if(term.Length<3 || sense.Length<2) return 0;
            if(term.Contains(sense)) return 55+20*sense.Length/term.Length;
            // Consecutive Han pairs preserve local word order while tolerating
            // added or missing characters in a longer description.
            int hits=0;
            for(int j=1;j<term.Length;j++)
                if(sense.Contains(term.Substring(j-1,2))) hits++;
            return hits<2 ? 0 : 36+90*hits/(sense.Length+term.Length-2);
        }
        sealed class Hit {
            public Entry Entry;
            public double Score;
        }
        List<Entry> ChineseLookup(string key,bool exact) {
            string query=string.Concat(Han.Matches(key).Cast<Match>().Select(m=>m.Value));
            LoadChinese();
            var terms=Expand(query);
            var ids=new HashSet<int>();
            foreach(var extra in extraIds)
                if(terms.Keys.Any(t=>everyday[extra.Key].Contains(t))) ids.Add(extra.Value);
            foreach(string term in terms.Keys) {
                if(term.Length==1) Postings(term[0],ids);
                else for(int i=1;i<term.Length;i++) Postings(((uint)term[i-1]<<16)|term[i],ids);
            }
            var hits=new List<Hit>();
            foreach(int id in ids) {
                Entry e=Get(id);
                string local;
                bool common=everyday.TryGetValue(e.Word,out local);
                if (common) e.Summary=local;
                string gloss=Tags.Replace(e.Summary+"\n"+e.Meaning,"");
                int best=0,index=0;
                string selected=null;
                foreach(Match match in Han.Matches(gloss)) {
                    string sense=match.Value;
                    foreach(var term in terms) {
                        int score=Similarity(sense,term.Key)-term.Value-Math.Min(index*3,17);
                        if(score>best) {best=score;selected=sense;}
                    }
                    ++index;
                }
                if(best<30) continue;
                int rank=Rank(id);
                double quality=rank>=100000?-13:Math.Max(0,32-7*Math.Log10(Math.Max(rank,100)));
                if(e.Word.Contains(" ") || e.Word.Contains("-")) quality-=8;
                if(common && local.Contains(selected)) quality=Math.Max(quality,10)+7;
                if(common && !local.Contains(selected)) quality-=10;
                if(e.Meaning.StartsWith("[网络]")) quality-=12;
                if(!e.Summary.Contains(selected)) e.Summary=selected;
                if(common && !e.Meaning.Contains(selected)) e.Meaning=local+"\n"+e.Meaning;
                hits.Add(new Hit {Entry=e,Score=best+quality});
            }
            double cutoff=hits.Count==0?0:hits.Max(h=>h.Score)-27;
            return hits.Where(h=>h.Score>=cutoff).OrderByDescending(h=>h.Score).ThenBy(h=>h.Entry.Word.Length)
                .ThenBy(h=>h.Entry.Word,StringComparer.Ordinal).Take(exact?1:5).Select(h=>h.Entry).ToList();
        }
    }
}
