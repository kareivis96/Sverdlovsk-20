// Разбор JSON с сохранением порядка ключей: таблицы добычи выбираются по порядку записей.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace S20.Sim
{
    public sealed class J
    {
        public List<(string k, J v)> obj;
        public List<J> arr;
        public string str;
        public double num;
        public bool isNum, isBool, bit;

        public bool IsNull => obj == null && arr == null && str == null && !isNum && !isBool;
        public J this[string k] { get { if (obj != null) foreach (var e in obj) if (e.k == k) return e.v; return null; } }
        public J this[int i] => arr[i];
        public int Count => arr?.Count ?? obj?.Count ?? 0;
        public bool Has(string k) { var v = this[k]; return v != null && !v.IsNull; }
        public double N(string k, double def = 0) { var v = this[k]; return v != null && v.isNum ? v.num : def; }
        public int I(string k, int def = 0) { var v = this[k]; return v != null && v.isNum ? (int)Math.Floor(v.num + 0.5) : def; }
        public string S(string k, string def = null) => this[k]?.str ?? def;
        public bool B(string k) { var v = this[k]; return v != null && v.isBool && v.bit; }
        public string[] Strings(string k) { var v = this[k]; if (v?.arr == null) return null; var o = new string[v.arr.Count]; for (int i = 0; i < o.Length; i++) o[i] = v.arr[i].str; return o; }
        public double[] Nums(string k) { var v = this[k]; if (v?.arr == null) return null; var o = new double[v.arr.Count]; for (int i = 0; i < o.Length; i++) o[i] = v.arr[i].num; return o; }

        public static J Parse(string text) { int p = 0; var r = Val(text, ref p); return r; }

        static void Ws(string s, ref int p) { while (p < s.Length && (s[p] <= ' ' || s[p] == '\uFEFF')) p++; }
        static J Val(string s, ref int p)
        {
            Ws(s, ref p);
            char c = s[p];
            if (c == '{')
            {
                var o = new J { obj = new List<(string, J)>() }; p++; Ws(s, ref p);
                if (s[p] == '}') { p++; return o; }
                for (;;)
                {
                    Ws(s, ref p); string k = Str(s, ref p); Ws(s, ref p);
                    if (s[p] != ':') throw new FormatException("JSON: ожидалось ':' в позиции " + p);
                    p++; o.obj.Add((k, Val(s, ref p))); Ws(s, ref p);
                    if (s[p] == ',') { p++; continue; }
                    if (s[p] == '}') { p++; return o; }
                    throw new FormatException("JSON: ожидалось '}' в позиции " + p);
                }
            }
            if (c == '[')
            {
                var o = new J { arr = new List<J>() }; p++; Ws(s, ref p);
                if (s[p] == ']') { p++; return o; }
                for (;;)
                {
                    o.arr.Add(Val(s, ref p)); Ws(s, ref p);
                    if (s[p] == ',') { p++; continue; }
                    if (s[p] == ']') { p++; return o; }
                    throw new FormatException("JSON: ожидалось ']' в позиции " + p);
                }
            }
            if (c == '"') return new J { str = Str(s, ref p) };
            if (string.CompareOrdinal(s, p, "true", 0, 4) == 0) { p += 4; return new J { isBool = true, bit = true }; }
            if (string.CompareOrdinal(s, p, "false", 0, 5) == 0) { p += 5; return new J { isBool = true }; }
            if (string.CompareOrdinal(s, p, "null", 0, 4) == 0) { p += 4; return new J(); }
            int a = p; while (p < s.Length && "+-0123456789.eE".IndexOf(s[p]) >= 0) p++;
            return new J { isNum = true, num = double.Parse(s.Substring(a, p - a), NumberStyles.Float, CultureInfo.InvariantCulture) };
        }
        static string Str(string s, ref int p)
        {
            if (s[p] != '"') throw new FormatException("JSON: ожидалась строка в позиции " + p);
            p++; var b = new StringBuilder();
            while (s[p] != '"')
            {
                char c = s[p++];
                if (c != '\\') { b.Append(c); continue; }
                c = s[p++];
                if (c == 'n') b.Append('\n'); else if (c == 't') b.Append('\t'); else if (c == 'r') b.Append('\r'); else if (c == 'b') b.Append('\b'); else if (c == 'f') b.Append('\f');
                else if (c == 'u') { b.Append((char)int.Parse(s.Substring(p, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture)); p += 4; }
                else b.Append(c);
            }
            p++; return b.ToString();
        }
    }
}
