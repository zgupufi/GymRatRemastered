using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace GymRatService.Repository.Search;

public static partial class ExerciseSearchMatcher
{
    private const int MinimumWordLength = 3;

    private const int MinimumStemLength = 4;

    private static readonly string[] JoinedPairs =
    [
        "pull down", "push down", "pull over", "kick back", "skull crusher", "cross over", "dead lift",
    ];

    private static readonly Dictionary<string, string> ShortForms = new()
    {
        ["db"] = "dumbbell",
        ["dbs"] = "dumbbell",
        ["dumbell"] = "dumbbell",
        ["dumbells"] = "dumbbell",
        ["bb"] = "barbell",
        ["bw"] = "bodyweight",
        ["flys"] = "fly",
        ["flyes"] = "fly",
        ["flies"] = "fly",
        ["flye"] = "fly",
        ["abs"] = "core",
        ["pecs"] = "chest",
        ["tris"] = "tricep",
        ["bis"] = "bicep",
    };

    private static readonly HashSet<string> KeptPlurals = new(StringComparer.Ordinal) { "lats" };

    public static ExerciseSearchQuery Parse(string? term)
    {
        var canonical = Canonicalize(term);
        var words = canonical
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(Stem)
            .ToList();

        return new ExerciseSearchQuery(words, canonical, !string.IsNullOrWhiteSpace(term));
    }

    public static ExerciseSearchRank? Match(ExerciseSearchQuery query, ExerciseSearchCandidate candidate)
    {
        if (query.IsEmpty)
        {
            return null;
        }

        var nameWords = candidate.Names.SelectMany(name => Words(Canonicalize(name))).ToList();
        var termWords = candidate.SearchTerms.SelectMany(terms => Words(Canonicalize(terms))).ToList();
        var primaryWords = candidate.Equipment.ToString().ToLowerInvariant().Split(' ')
            .Concat(Words(candidate.MainMuscle.ToString()))
            .ToList();
        var secondaryWords = candidate.SecondaryMuscles.SelectMany(muscle => Words(muscle.ToString())).ToList();

        var worst = ExerciseSearchRank.NameOrSearchTerms;

        foreach (var word in query.Words)
        {
            var rank = RankOf(word, nameWords, termWords, primaryWords, secondaryWords);

            if (rank is null)
            {
                return null;
            }

            if (rank > worst)
            {
                worst = rank.Value;
            }
        }

        return worst == ExerciseSearchRank.NameOrSearchTerms && IsExactName(query, candidate)
            ? ExerciseSearchRank.ExactName
            : worst;
    }

    private static ExerciseSearchRank? RankOf(
        string word,
        List<string> nameWords,
        List<string> termWords,
        List<string> primaryWords,
        List<string> secondaryWords)
    {
        if (StartsAnyWord(nameWords, word))
        {
            return ExerciseSearchRank.NameOrSearchTerms;
        }

        if (word.Length < MinimumWordLength)
        {
            return null;
        }

        if (StartsAnyWord(termWords, word))
        {
            return ExerciseSearchRank.NameOrSearchTerms;
        }

        if (StartsAnyWord(primaryWords, word))
        {
            return ExerciseSearchRank.MainMuscleOrEquipment;
        }

        return StartsAnyWord(secondaryWords, word) ? ExerciseSearchRank.SecondaryMuscle : null;
    }

    private static bool StartsAnyWord(List<string> words, string prefix) =>
        words.Any(word => word.StartsWith(prefix, StringComparison.Ordinal));

    private static bool IsExactName(ExerciseSearchQuery query, ExerciseSearchCandidate candidate) =>
        candidate.Names.Any(name => SameName(query.Canonical, Canonicalize(name)));

    private static bool SameName(string left, string right) =>
        left == right
        || left + "s" == right || left + "es" == right
        || right + "s" == left || right + "es" == left;

    private static IEnumerable<string> Words(string text) =>
        CamelCase().Replace(text, "$1 $2").ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static string Stem(string word)
    {
        if (word.Length >= MinimumStemLength + 2 && word.EndsWith("ing", StringComparison.Ordinal))
        {
            var stem = word[..^3];

            return stem.Length > 3 && stem[^1] == stem[^2] && !stem.EndsWith("ss", StringComparison.Ordinal) ? stem[..^1] : stem;
        }

        if (word.Length >= MinimumStemLength + 1 && word.EndsWith("sses", StringComparison.Ordinal))
        {
            return word[..^2];
        }

        return word.Length >= MinimumStemLength && word.EndsWith('s') && !word.EndsWith("ss", StringComparison.Ordinal) && !KeptPlurals.Contains(word)
            ? word[..^1]
            : word;
    }

    private static string Canonicalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var result = Normalize(text);

        foreach (var pair in JoinedPairs)
        {
            result = Regex.Replace(result, $@"\b{pair}(s?)\b", pair.Replace(" ", string.Empty) + "$1");
        }

        result = WoodChopRegex().Replace(result, "woodchop");
        result = SplitUpRegex().Replace(result, "$1 up");
        result = FacePullRegex().Replace(result, "face pull");

        var words = result
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => ShortForms.GetValueOrDefault(word, word));

        return string.Join(' ', words);
    }

    private static string Normalize(string text)
    {
        var decomposed = text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);

        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            builder.Append(char.IsLetterOrDigit(character) ? character : ' ');
        }

        return MultipleSpaces().Replace(builder.ToString(), " ").Trim();
    }

    [GeneratedRegex(@"\bwood chop")]
    private static partial Regex WoodChopRegex();

    [GeneratedRegex(@"\b(pull|push|chin|sit|step)ups?\b")]
    private static partial Regex SplitUpRegex();

    [GeneratedRegex(@"\bfacepulls?\b")]
    private static partial Regex FacePullRegex();

    [GeneratedRegex(@"([a-z])([A-Z])")]
    private static partial Regex CamelCase();

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultipleSpaces();
}
