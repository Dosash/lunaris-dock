using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Lunaris
{
    internal static class LaunchSearch
    {
        private static readonly CompareInfo Compare = CultureInfo.InvariantCulture.CompareInfo;
        private const CompareOptions Options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

        internal static List<LibraryItem> Find(IEnumerable<LibraryItem> source, string query, out string correctedQuery)
        {
            correctedQuery = null;
            string[] words = query.Split((char[])null, StringSplitOptions.RemoveEmptyEntries)
                .Where(word => Compare.Compare(word, "", Options) != 0).ToArray();
            if (words.Length == 0) return new List<LibraryItem>();

            var items = source.ToList();
            var matches = Match(items, words);
            if (matches.Count > 0) return matches;

            // Only retry a missed query. Never displace a result in the user's own layout.
            string alternate = OtherLayout(String.Join(" ", words));
            if (alternate == null) return matches;
            matches = Match(items, alternate.Split(' '));
            if (matches.Count > 0) correctedQuery = alternate;
            return matches;
        }

        private static List<LibraryItem> Match(List<LibraryItem> items, string[] words)
        {
            string phrase = String.Join(" ", words);
            var matches = new List<KeyValuePair<int, LibraryItem>>();
            foreach (var item in items)
            {
                if (String.IsNullOrEmpty(item.Name)) continue;
                int rank = Rank(item.Name, phrase, words);
                if (rank >= 0) matches.Add(new KeyValuePair<int, LibraryItem>(rank, item));
            }
            return matches.OrderBy(pair => pair.Key)
                .ThenBy(pair => pair.Value.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(pair => pair.Value.Id, StringComparer.OrdinalIgnoreCase)
                .Select(pair => pair.Value).ToList();
        }

        private static int Rank(string name, string phrase, string[] words)
        {
            if (Compare.IsPrefix(name, phrase, Options))
            {
                if (String.Equals(name, phrase, StringComparison.OrdinalIgnoreCase)) return 0;
                return Compare.Compare(name, phrase, Options) == 0 ? 1 : 2;
            }

            // Words can occur in any order. Prefer word starts even when the first
            // occurrence is in the middle of another word (e.g. "Notepad Pad").
            bool allAtStart = true;
            foreach (string word in words)
            {
                int at = Compare.IndexOf(name, word, Options);
                if (at < 0) return words.Length == 1 && HasInitials(name, word) ? 5 : -1;
                while (at > 0 && IsWordChar(name[at - 1]))
                    at = Compare.IndexOf(name, word, at + 1, Options);
                if (at < 0) allAtStart = false;
            }
            return allAtStart ? 3 : 4;
        }

        private static bool IsWordChar(char c)
        {
            return Char.IsLetterOrDigit(c) || Char.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark;
        }

        private static bool HasInitials(string name, string word)
        {
            if (word.Length < 2 || word.Length > name.Length) return false;
            var initials = new StringBuilder();
            for (int i = 0; i < name.Length; ++i)
                if (Char.IsLetterOrDigit(name[i]) && (i == 0 || !IsWordChar(name[i - 1])))
                    initials.Append(name[i]);
            return initials.Length >= 2 && Compare.IndexOf(initials.ToString(), word, Options) >= 0;
        }

        private static string OtherLayout(string query)
        {
            const string latin = "`qwertyuiop[]asdfghjkl;'zxcvbnm,./";
            const string cyrillic = "ёйцукенгшщзхъфывапролджэячсмитьбю.";
            string lower = query.ToLowerInvariant();
            int en = 0, ru = 0;
            foreach (char c in lower)
            {
                if (!Char.IsLetter(c)) continue;
                if (latin.IndexOf(c) >= 0) ++en;
                else if (cyrillic.IndexOf(c) >= 0) ++ru;
                else return null;
            }
            if (en + ru < 2 || (en > 0 && ru > 0)) return null;

            string from = en > 0 ? latin : cyrillic;
            string to = en > 0 ? cyrillic : latin;
            var result = new StringBuilder(lower.Length);
            foreach (char c in lower)
            {
                int key = from.IndexOf(c);
                result.Append(key < 0 ? c : to[key]);
            }
            return result.ToString();
        }
    }
}
