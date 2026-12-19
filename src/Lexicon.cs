using System;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Text;
using System.Text.RegularExpressions;

namespace QuickDict {
    sealed class Entry {
        public string Word, Phonetic, Summary, Meaning;
        public string Form,Variants;
        public Entry Root;
        public bool Correction;
        static readonly Regex Label = new Regex(@"^(?:(?:[a-z]+\.\s*)|(?:\[[^\]]+\]\s*))+");
        public static string Brief(string meaning) {
            string line = Label.Replace(meaning.Split('\n')[0], "").Trim();
            string[] parts = line.Split('，', '；', ';', '。');
            if (parts.Length > 1 && parts[1].Trim().Length > 0)
                return parts[0] + "，" + parts[1].Trim();
            return line;
        }
    }

    // Only the pages touched by a query are read. Keys use ASCII ordinal order.
    sealed partial class Lexicon : IDisposable {
        readonly MemoryMappedFile file;
        readonly MemoryMappedViewAccessor view;
        public readonly int Count;
        static MemoryMappedFile MapReadOnly(string path) {
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
                return MemoryMappedFile.CreateFromFile(stream,null,0,MemoryMappedFileAccess.Read,HandleInheritability.None,true);
        }
        public Lexicon(string path) {
            folder=Path.GetDirectoryName(path);
            file = MapReadOnly(path);
            view = file.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            Count = view.ReadInt32(4);
            if (view.ReadInt32(0) != 0x31304451 || Count <= 0 || Count * 8L + 8 >= view.Capacity)
                throw new InvalidDataException();
        }
        public void Dispose() {
            if(english!=null) english.Dispose();
            if (chinese!=null) {chinese.Dispose();reverse.Dispose();}
            view.Dispose();file.Dispose();
        }
        int Offset(int i) { return view.ReadInt32(8 + i * 8); }
        int Rank(int i) { return view.ReadInt32(12 + i * 8); }
        string Read(ref int pos) {
            int size = view.ReadUInt16(pos);
            byte[] bytes = new byte[size];
            view.ReadArray(pos + 2, bytes, 0, size);
            pos += size + 2;
            return Encoding.UTF8.GetString(bytes);
        }
        Entry Get(int i) {
            int p = Offset(i);
            p += view.ReadUInt16(p) + 2;
            var e = new Entry { Word = Read(ref p), Phonetic = Read(ref p),
                                Summary = Read(ref p), Meaning = Read(ref p) };
            if (e.Summary.Length == 0) e.Summary = Entry.Brief(e.Meaning);
            return e;
        }
        int Lower(string key) {
            int lo = 0, hi = Count;
            while (lo < hi) {
                int mid = (lo + hi) / 2, pos = Offset(mid);
                if (string.CompareOrdinal(Read(ref pos), key) < 0) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }
        public List<Entry> Find(string input, bool exact) {
            string key = input.Trim().ToLowerInvariant().Replace('’', '\'');
            var found = new List<Entry>();
            if (key.Length == 0) return found;
            if (Han.IsMatch(key)) return ChineseLookup(key,exact);
            int start = Lower(key), stop = Lower(key + "\u007f");
            if (start >= stop) return found;
            bool match = view.ReadUInt16(Offset(start)) == key.Length;
            if (exact) {
                if (match) found.Add(Get(start));
                return found;
            }
            const int limit = 5;
            var best = new int[limit];
            var scores = new int[limit];
            int n = 0;
            for (int i = start; i < stop; ++i) {
                int score = Rank(i);
                if (match && i == start && (score < 100000 || Get(i).Word == key)) score = -1;
                int j = n;
                while (j > 0 && scores[j - 1] > score) {
                    if (j < limit) { scores[j] = scores[j - 1]; best[j] = best[j - 1]; }
                    --j;
                }
                if (j < limit) { scores[j] = score; best[j] = i; n = Math.Min(limit, n + 1); }
            }
            for (int j = 0; j < n; ++j) found.Add(Get(best[j]));
            return found;
        }
    }
}
