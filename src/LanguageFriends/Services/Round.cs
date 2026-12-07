using LanguageFriends.Models;

namespace LanguageFriends.Services;

/// <summary>The games. <see cref="Count"/> asks the numbers in order, 1, 2, 3 … up to the difficulty's top.</summary>
public enum GameMode { Letters, Words, Numbers, Count }

/// <summary>A tile the child can tap: a letter, a picture or a number. <see cref="Sub"/> is the small text under it.</summary>
public sealed record Choice(string Key, string Display, string? Sub = null);

/// <summary>
/// One question: what is said in the language being learned (<see cref="TargetAudio"/>), the same thing in the
/// child's own language for help (<see cref="OwnAudio"/>, null when there is none, e.g. a letter their alphabet
/// doesn't have), the written forms, and the tiles to choose from.
/// </summary>
public sealed record Question(
    string AnswerKey,
    string TargetText,
    string? OwnText,
    string TargetAudio,
    string? OwnAudio,
    IReadOnlyList<Choice> Choices);

/// <summary>
/// The rules of a round of <see cref="Length"/> questions.
/// <list type="bullet">
/// <item>Level 1 "see and hear": the question is written in both languages (letters: the letter is shown);
///   letters and numbers in order.</item>
/// <item>Level 2 "read and hear": written only in the language being learned (letters: not written).</item>
/// <item>Level 3 "just listen": nothing written; letters and numbers shuffled.</item>
/// </list>
/// The answer is always written in both languages once it has been found.
/// <para>The difficulty (1 easy, 2 medium, 3 hard) sets how many pictures there are to choose from (3, 6 or 9)
/// and how far the numbers go (1–10, 1–20 or 1–30). It doesn't change the letters game.</para>
/// </summary>
public sealed class Round
{
    public const int Length = 10;

    private readonly List<Question> _questions;

    public GameMode Mode { get; }
    public int Level { get; }
    public int Difficulty { get; }
    public Language From { get; }
    public Language To { get; }

    public int Index { get; private set; }
    public int Score { get; private set; }

    /// <summary>Wrong taps on the current question.</summary>
    public int Misses { get; private set; }

    public HashSet<string> Wrong { get; } = [];

    public bool Solved { get; private set; }

    public Question Current => _questions[Index];
    public bool IsLast => Index == _questions.Count - 1;
    public int Count => _questions.Count;

    /// <summary>The question shows its text in the language being learned.</summary>
    public bool ShowTarget => Level == 1 || (Level == 2 && Mode != GameMode.Letters);

    /// <summary>
    /// The child's own kid shows the word written in the child's own language: in the number games at level 1
    /// and once the number is found. Never in the Words game, where the picture says it (it is still spoken).
    /// </summary>
    public bool ShowOwn => Level == 1 && Mode is GameMode.Numbers or GameMode.Count;

    /// <summary>The child's own kid shows the answer written in the child's own language once it is found.</summary>
    public bool ShowOwnAnswer => Mode != GameMode.Words;

    /// <summary>After two misses the right tile starts to glow.</summary>
    public bool ShowHint => Misses >= 2;

    /// <summary>How many pictures to choose from at each difficulty.</summary>
    public static int Pictures(int difficulty) => difficulty switch { 1 => 3, 2 => 6, _ => 9 };

    /// <summary>The highest number at each difficulty.</summary>
    public static int TopNumber(int difficulty) => difficulty switch { 1 => 10, 2 => 20, _ => 30 };

    public Round(GameData data, GameMode mode, int level, Language from, Language to, int difficulty = 1, Random? random = null)
    {
        var rnd = random ?? Random.Shared;
        Mode = mode;
        Level = Math.Clamp(level, 1, 3);
        Difficulty = Math.Clamp(difficulty, 1, 3);
        From = from;
        To = to;
        _questions = mode switch
        {
            GameMode.Letters => LetterQuestions(data, rnd),
            GameMode.Numbers => NumberQuestions(data, rnd, inOrder: false),
            GameMode.Count => NumberQuestions(data, rnd, inOrder: true),
            _ => WordQuestions(data, rnd),
        };
    }

    /// <summary>Records a tap. Returns true when it is the right tile.</summary>
    public bool Answer(string key)
    {
        if (Solved || Wrong.Contains(key)) return false;
        if (key == Current.AnswerKey)
        {
            Solved = true;
            if (Misses == 0) Score++;
            return true;
        }
        Wrong.Add(key);
        Misses++;
        return false;
    }

    /// <summary>Shows the answer without it being found (the ➜ button): the question gets no point.</summary>
    public void Reveal()
    {
        if (Solved) return;
        Solved = true;
        Misses++;
    }

    public void Next()
    {
        if (IsLast) return;
        Index++;
        Misses = 0;
        Solved = false;
        Wrong.Clear();
    }

    /// <summary>1–3 stars: everything right first time is 3, at least 70 % is 2, and finishing always gives 1.</summary>
    public int Stars => Score >= Count ? 3 : Score * 10 >= Count * 7 ? 2 : 1;

    private List<Question> LetterQuestions(GameData data, Random rnd)
    {
        var target = data[To.Code].Alphabet;
        var own = data[From.Code].Alphabet;
        var tiles = target.Select(l => new Choice(l, l, Level == 1 ? To.Lower(l) : null)).ToList();
        if (Level == 3) Shuffle(tiles, rnd);

        var picks = Enumerable.Range(0, target.Count).ToList();
        Shuffle(picks, rnd);
        return picks.Take(Length).Select(i =>
        {
            var letter = target[i];
            var ownIndex = own.IndexOf(letter);
            return new Question(
                letter, letter, ownIndex >= 0 ? letter : null,
                GameData.LetterAudio(To.Code, i),
                ownIndex >= 0 ? GameData.LetterAudio(From.Code, ownIndex) : null,
                tiles);
        }).ToList();
    }

    /// <summary>
    /// The numbers 1 to the difficulty's top. <paramref name="inOrder"/> (the Count game) asks every one of them
    /// in order; otherwise 10 of them are asked in random order.
    /// </summary>
    private List<Question> NumberQuestions(GameData data, Random rnd, bool inOrder)
    {
        var target = data[To.Code].Numbers;
        var own = data[From.Code].Numbers;
        var top = Math.Min(TopNumber(Difficulty), Math.Min(target.Count, own.Count));
        var tiles = Enumerable.Range(1, top)
            .Select(n => new Choice(n.ToString(), n.ToString(), Level == 1 ? target[n - 1] : null))
            .ToList();
        if (Level == 3) Shuffle(tiles, rnd);

        var picks = Enumerable.Range(1, top).ToList();
        if (!inOrder)
        {
            Shuffle(picks, rnd);
            picks = picks.Take(Length).ToList();
        }
        return picks.Select(n => new Question(
            n.ToString(), target[n - 1], own[n - 1],
            GameData.NumberAudio(To.Code, n), GameData.NumberAudio(From.Code, n),
            tiles)).ToList();
    }

    private List<Question> WordQuestions(GameData data, Random rnd)
    {
        // A word can be left out of a language (SKIP_WORDS in tools/build_data.py); it is then not used at
        // all when that language is either of the two.
        var words = data.Words.Where(w => !w.IsSkipped(To.Code) && !w.IsSkipped(From.Code)).ToList();
        var choices = Pictures(Difficulty);
        var picks = words.ToList();
        Shuffle(picks, rnd);
        return picks.Take(Length).Select(word =>
        {
            var others = words.Where(w => w != word).ToList();
            Shuffle(others, rnd);
            var tiles = others.Take(choices - 1).Append(word)
                .Select(w => new Choice(w.N, w.Emoji))
                .ToList();
            Shuffle(tiles, rnd);
            return new Question(
                word.N, word.Text[To.Code], word.Text[From.Code],
                GameData.WordAudio(To.Code, word), GameData.WordAudio(From.Code, word),
                tiles);
        }).ToList();
    }

    private static void Shuffle<T>(IList<T> list, Random rnd)
    {
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = rnd.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
