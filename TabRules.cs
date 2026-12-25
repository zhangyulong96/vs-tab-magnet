using System;
using System.Collections.Generic;
using System.Linq;

namespace RelatedTabs
{
    internal sealed class TabRules
    {
        private static readonly string[] Defaults =
        {
            ".h .hpp .hh .hxx .c .cpp .cc .cxx .inl",
            ".xaml .xaml.cs .xaml.vb",
            ".axaml .axaml.cs",
            ".razor .razor.cs .razor.css",
            ".cshtml .cshtml.cs .cshtml.css",
            ".aspx .aspx.cs .aspx.vb .aspx.designer.cs .aspx.designer.vb",
            ".cs .designer.cs .resx",
            ".vb .designer.vb .resx",
            ".component.ts .component.html .component.css .component.scss .component.spec.ts"
        };

        private readonly List<string[]> rules;
        internal TabRules(string text)
        {
            rules = Parse((text ?? DefaultText).Split(new[] { "\r\n", "\n" }, StringSplitOptions.None));
        }

        internal static string DefaultText => string.Join(Environment.NewLine, Defaults);

        internal static List<string[]> Parse(IEnumerable<string> lines)
        {
            List<string[]> result = new List<string[]>();
            int lineNumber = 0;
            foreach (string raw in lines)
            {
                lineNumber++;
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    continue;
                string[] suffixes = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (suffixes.Length < 2
                    || suffixes.Any(suffix => suffix.Length < 2 || suffix[0] != '.'
                        || suffix.Substring(1).Any(character => !char.IsLetterOrDigit(character)
                            && character != '.' && character != '_' && character != '-'))
                    || suffixes.Distinct(StringComparer.OrdinalIgnoreCase).Count() != suffixes.Length)
                    throw new FormatException("Invalid tab rule on line " + lineNumber + ".");
                result.Add(suffixes);
            }
            return result;
        }

        internal IEnumerable<TabFamily> FindGroups(List<Tab> tabs)
        {
            HashSet<Tab> used = new HashSet<Tab>();
            foreach (IGrouping<object, Tab> editor in tabs.GroupBy(tab => tab.Group))
            {
                foreach (string[] rule in rules)
                {
                    var candidates = editor.Where(tab => !used.Contains(tab))
                        .Select(tab => MatchSuffix(tab, rule))
                        .Where(match => match != null)
                        .GroupBy(match => match.Stem, StringComparer.OrdinalIgnoreCase);

                    foreach (IGrouping<string, Match> stem in candidates)
                    {
                        foreach (IGrouping<string, Match> directory in stem.GroupBy(
                            match => match.Tab.Directory, StringComparer.OrdinalIgnoreCase))
                        {
                            List<Tab> group = UniqueGroup(directory);
                            if (group.Count < 2)
                                continue;
                            used.UnionWith(group);
                            yield return new TabFamily(stem.Key, group);
                        }

                        foreach (IGrouping<object, Match> project in stem
                            .Where(match => !used.Contains(match.Tab) && match.Tab.Project != null)
                            .GroupBy(match => match.Tab.Project))
                        {
                            List<Tab> group = UniqueGroup(project);
                            if (group.Count < 2)
                                continue;
                            used.UnionWith(group);
                            yield return new TabFamily(stem.Key, group);
                        }
                    }
                }
            }
        }

        private static Match MatchSuffix(Tab tab, string[] suffixes)
        {
            int best = -1;
            int length = 0;
            for (int index = 0; index < suffixes.Length; index++)
            {
                string suffix = suffixes[index];
                if (suffix.Length > length && tab.FileName.Length > suffix.Length
                    && tab.FileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    best = index;
                    length = suffix.Length;
                }
            }
            return best < 0 ? null : new Match(tab, tab.FileName.Substring(0, tab.FileName.Length - length), best);
        }

        private static List<Tab> UniqueGroup(IEnumerable<Match> candidates)
        {
            List<Match> ordered = candidates.OrderBy(match => match.Position).ToList();
            for (int index = 1; index < ordered.Count; index++)
                if (ordered[index - 1].Position == ordered[index].Position)
                    return new List<Tab>();
            return ordered.Select(match => match.Tab).ToList();
        }

        private sealed class Match
        {
            internal readonly Tab Tab;
            internal readonly string Stem;
            internal readonly int Position;

            internal Match(Tab tab, string stem, int position)
            {
                Tab = tab;
                Stem = stem;
                Position = position;
            }
        }
    }

    internal sealed class TabFamily
    {
        internal readonly string Name;
        internal readonly List<Tab> Tabs;

        internal TabFamily(string name, List<Tab> tabs)
        {
            Name = name;
            Tabs = tabs;
        }

        internal string SuffixOf(Tab tab) => tab.FileName.Substring(Name.Length);
    }
}
