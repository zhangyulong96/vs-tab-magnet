using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace RelatedTabs
{
    internal sealed class LanguageResources
    {
        private const string EnglishResource = "TabMagnet.Languages.en.xml";
        private static readonly LanguageResources EmbeddedEnglish = LoadEmbeddedEnglish();
        internal static readonly IReadOnlyList<LanguageResources> Available = LoadAvailable();
        private readonly Dictionary<string, string> messages;

        public string Code { get; }
        public string Name { get; }

        private LanguageResources(string code, string name, Dictionary<string, string> messages)
        {
            Code = code;
            Name = name;
            this.messages = messages;
        }

        internal static string DefaultCode
        {
            get
            {
                CultureInfo culture = CultureInfo.CurrentUICulture;
                LanguageResources match = Available.FirstOrDefault(language => CodeEquals(language.Code, culture.Name))
                    ?? Available.FirstOrDefault(language => CodeEquals(language.Code.Split('-')[0],
                        culture.TwoLetterISOLanguageName));
                return match?.Code ?? "en";
            }
        }

        internal static LanguageResources Find(string code) =>
            Available.FirstOrDefault(language => CodeEquals(language.Code, code)) ?? EmbeddedEnglish;

        internal string Get(string key)
        {
            string value;
            if (messages.TryGetValue(key, out value))
                return value;
            return EmbeddedEnglish.messages.TryGetValue(key, out value) ? value : key;
        }

        private static bool CodeEquals(string first, string second) =>
            string.Equals(first, second, StringComparison.OrdinalIgnoreCase);

        private static LanguageResources LoadEmbeddedEnglish()
        {
            using (Stream stream = typeof(LanguageResources).Assembly.GetManifestResourceStream(EnglishResource))
                return Read(stream);
        }

        private static IReadOnlyList<LanguageResources> LoadAvailable()
        {
            Dictionary<string, LanguageResources> languages = new Dictionary<string, LanguageResources>(
                StringComparer.OrdinalIgnoreCase) { { EmbeddedEnglish.Code, EmbeddedEnglish } };
            string folder = Path.Combine(Path.GetDirectoryName(typeof(LanguageResources).Assembly.Location), "Languages");
            if (!Directory.Exists(folder))
                return languages.Values.ToList();

            string[] files;
            try { files = Directory.GetFiles(folder, "*.xml"); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                return languages.Values.ToList();
            }

            foreach (string file in files)
            {
                try
                {
                    using (Stream stream = File.OpenRead(file))
                    {
                        LanguageResources language = Read(stream);
                        languages[language.Code] = language;
                    }
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException
                    || error is XmlException || error is ArgumentException || error is FormatException)
                {
                    // An invalid translation must not prevent the options page from loading.
                }
            }
            return languages.Values.OrderBy(language => language.Code, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static LanguageResources Read(Stream stream)
        {
            XmlReaderSettings settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = 65536
            };
            using (XmlReader reader = XmlReader.Create(stream, settings))
            {
                XElement root = XDocument.Load(reader).Root;
                string code = (string)root?.Attribute("code");
                string name = (string)root?.Attribute("name");
                if (root?.Name != "language" || string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
                    throw new FormatException("A language resource needs a culture code and display name.");
                CultureInfo.GetCultureInfo(code);
                Dictionary<string, string> messages = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (XElement entry in root.Elements("text"))
                {
                    string key = (string)entry.Attribute("key");
                    if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(entry.Value) || messages.ContainsKey(key))
                        throw new FormatException("A language resource must have unique keys and nonempty translations.");
                    messages.Add(key, entry.Value);
                }
                return new LanguageResources(code, name, messages);
            }
        }
    }
}
