using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Media;

namespace RelatedTabs
{
    internal sealed class TabAppearance
    {
        internal readonly double NameGap;
        internal readonly double SuffixGap;
        internal readonly Dictionary<string, Brush> Colors;

        internal TabAppearance(double nameGap, double suffixGap, string colors)
        {
            NameGap = CheckedGap(nameGap);
            SuffixGap = CheckedGap(suffixGap);
            Colors = ParseColors(colors);
        }

        private static double CheckedGap(double value)
        {
            if (double.IsNaN(value) || value < 0 || value > 48)
                throw new FormatException("Tab spacing must be between 0 and 48.");
            return value;
        }

        private static Dictionary<string, Brush> ParseColors(string text)
        {
            Dictionary<string, Brush> colors = new Dictionary<string, Brush>(StringComparer.OrdinalIgnoreCase);
            string[] lines = (text ?? string.Empty).Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            for (int line = 0; line < lines.Length; line++)
            {
                string entry = lines[line].Trim();
                if (entry.Length == 0 || entry[0] == '#')
                    continue;
                string[] parts = entry.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                uint rgb;
                if (parts.Length != 2 || parts[0].Length < 2 || parts[0][0] != '.' || parts[1].Length != 7
                    || parts[1][0] != '#' || !uint.TryParse(parts[1].Substring(1), NumberStyles.AllowHexSpecifier,
                        CultureInfo.InvariantCulture, out rgb) || colors.ContainsKey(parts[0]))
                    throw new FormatException("Invalid suffix color on line " + (line + 1) + ". Use .h #RRGGBB.");
                SolidColorBrush brush = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
                brush.Freeze();
                colors.Add(parts[0], brush);
            }
            return colors;
        }
    }
}
