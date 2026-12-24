using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;

namespace LibertyRebuilt
{
    // The texts of the launcher are English in the source. lang\<code>.txt holds the translations.
    public static class L
    {
        // A new language: add lang\<code>.txt and a line here.
        public static readonly string[] Codes = { "en", "ru" };
        public static readonly string[] Names = { "English", "Русский" };

        public static string Code { get; private set; }
        public static Dictionary<string, string> Words { get; private set; }

        static L() { Code = "en"; Words = new Dictionary<string, string>(); }

        // choice: a code, or an empty text for the language of Windows.
        public static void Use(string choice)
        {
            string code = Codes.Contains(choice) ? choice : FromWindows();
            Code = code;
            Words = Read(code);
            var culture = new CultureInfo(code == "ru" ? "ru-RU" : "en-US");
            Thread.CurrentThread.CurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentCulture = culture;
        }

        // Many people keep an English Windows with the formats of their own country, so both count.
        static string FromWindows()
        {
            foreach (var c in new[] { CultureInfo.InstalledUICulture, CultureInfo.CurrentUICulture, regional })
                if (c.TwoLetterISOLanguageName != "en" && Codes.Contains(c.TwoLetterISOLanguageName)) return c.TwoLetterISOLanguageName;
            return "en";
        }
        static readonly CultureInfo regional = CultureInfo.CurrentCulture;

        public static Dictionary<string, string> Read(string code)
        {
            var words = new Dictionary<string, string>();
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(code + ".txt"))
            {
                if (s == null) return words;
                string text = null, line;
                using (var reader = new StreamReader(s, Encoding.UTF8))
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (line.StartsWith("\t")) { if (text != null) words[text] = Plain(line.Substring(1)); text = null; }
                        else if (line.Length > 0 && line[0] != '#') text = Plain(line);
                    }
            }
            return words;
        }

        static string Plain(string s) { return s.Replace("\\\\", "\u0001").Replace("\\n", "\n").Replace("\u0001", "\\"); }

        public static string T(string text)
        {
            string found;
            return text != null && Words.TryGetValue(text, out found) ? found : text;
        }

        public static string T(string text, params object[] values) { return string.Format(T(text), values); }
    }
}
