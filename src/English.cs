using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace QuickDict {
    sealed partial class Lexicon {
        BinaryReader english;
        long formsOffset;
        int formsCount,spellCount;
        Dictionary<string,int> spelling;
        bool englishUnavailable;
        static readonly Regex EnglishWord=new Regex("^[a-z]{2,40}$");

        // All access is serialized by the same lock as the main index. Open
        // lazily and leave the larger inflection table on disk.
        void OpenEnglish() {
            if(english!=null) return;
            english=new BinaryReader(File.OpenRead(Path.Combine(folder,"english.qd")));
            if(english.ReadUInt32()!=0x31304e45) throw new InvalidDataException();
            spellCount=english.ReadInt32();
            if(spellCount<1 || spellCount>1000000) throw new InvalidDataException();
            english.BaseStream.Position=english.ReadInt32();
            formsCount=english.ReadInt32();
            formsOffset=english.BaseStream.Position;
            if(formsCount<=0 || formsOffset+4L*formsCount>english.BaseStream.Length) throw new InvalidDataException();
        }
        string[] Forms(string word) {
            int lo=0,hi=formsCount;
            while(lo<hi) {
                int mid=(lo+hi)/2;
                english.BaseStream.Position=formsOffset+4L*mid;
                english.BaseStream.Position=english.ReadInt32();
                string row=Encoding.UTF8.GetString(english.ReadBytes(english.ReadUInt16()));
                int n=row.IndexOf('\t');
                if(n<0) throw new InvalidDataException();
                int cmp=String.CompareOrdinal(row.Substring(0,n),word);
                if(cmp==0) return row.Split('\t');
                if(cmp<0) lo=mid+1;else hi=mid;
            }
            return null;
        }
        void LoadSpelling() {
            if(spelling!=null) return;
            var words=new Dictionary<string,int>(spellCount,StringComparer.Ordinal);
            english.BaseStream.Position=12;
            for(int i=0;i<spellCount;i++) words[english.ReadString()]=english.ReadInt32();
            spelling=words;
        }
        IEnumerable<string> Corrections(string key) {
            LoadSpelling();
            var scores=new Dictionary<string,double>();
            Action<string,double> consider=delegate(string word,double penalty) {
                int rank;
                if(word==key || !spelling.TryGetValue(word,out rank)) return;
                double score=Math.Log10(10+rank)+penalty,old;
                if(!scores.TryGetValue(word,out old) || score<old) scores[word]=score;
            };
            for(int i=0;i<=key.Length;i++) {
                string left=key.Substring(0,i),right=key.Substring(i);
                if(i<key.Length) {
                    consider(left+right.Substring(1),i>0 && key[i-1]==key[i]?-1.8:.4);
                    if(i+1<key.Length) consider(left+key[i+1]+key[i]+right.Substring(2),-1.6);
                }
                for(char c='a';c<='z';c++) {
                    consider(left+c+right,i>0 && key[i-1]==c?-2.1:0);
                    if(i<key.Length) consider(left+c+right.Substring(1),.7);
                }
            }
            return scores.OrderBy(pair=>pair.Value).ThenBy(pair=>pair.Key,StringComparer.Ordinal).Take(3).Select(pair=>pair.Key);
        }
        public List<Entry> Lookup(string input,bool exact,bool correct) {
            var list=Find(input,exact);
            string key=input.Trim().ToLowerInvariant();
            if(englishUnavailable || !EnglishWord.IsMatch(key)) return list;
            try {
                OpenEnglish();
                var fields=Forms(key);
                var match=list.Find(e=>String.Equals(e.Word,key,StringComparison.OrdinalIgnoreCase));
                if(fields!=null && fields.Length==4) {
                    if(fields[1]!="" && fields[2]!="") {
                        var root=Find(fields[1],true).FirstOrDefault();
                        if(root!=null) {
                            root.Variants=fields[3];
                            string label=root.Word+" 的"+fields[2];
                            if(match==null) {
                                match=new Entry {Word=key,Summary=label,Meaning=label};
                                list.Insert(0,match);
                            }
                            match.Root=root;match.Form=label;
                            if(!exact) {
                                match.Summary=label;
                                list.RemoveAll(e=>e.Word==root.Word);
                                list.Insert(1,root);
                                return list.Take(5).ToList();
                            }
                        }
                    }
                    if(match!=null) match.Variants=fields[3];
                }
                if(exact || !correct || key.Length<3 || key.Length>24 || (match!=null && match.Root!=null)) return list;
                // Keep ordinary high-frequency completions and exact words ahead
                // of speculative fixes. Rare abbreviations can coexist with a hint.
                int first=Lower(key);
                if(match!=null && Rank(first)<30000) return list;
                if(match==null && list.Count>0 && Rank(Lower(list[0].Word.ToLowerInvariant()))<10000) return list;
                int slot=match==null?0:1;
                foreach(var word in Corrections(key)) {
                    var candidate=Find(word,true).FirstOrDefault();
                    if(candidate==null || list.Exists(e=>e.Word==candidate.Word)) continue;
                    candidate.Correction=true;
                    list.Insert(slot++,candidate);
                }
                return list.Take(5).ToList();
            } catch(Exception ex) {
                if(!(ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException ||
                     ex is ArgumentException || ex is FormatException)) throw;
                englishUnavailable=true;
                return list;
            }
        }
    }
}
