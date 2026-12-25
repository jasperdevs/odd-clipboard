using System.Text;

namespace OddClipboard.Tests;

/// <summary>Copies and pictures that look like real ones and are the same every time, for measuring and comparing.</summary>
internal static class MadeUp
{
    private static readonly string[] Syllables = "ba ber bri ca chen co da del dor e el en fa fer fin ga gel gra ha hol in ka ker la len lin ma mer mo na nor o pa per pla qui ra ren ri sa sen sta ta ter tin u va ver vi wa wen zo".Split(' ');
    private static readonly string[] Common = "the and meeting on Thursday please send invoice address Berlin coffee window update version file picture Müller Zoë résumé garden order number about yesterday report customer Straße project final draft thanks hello weekend train ticket password reset account".Split(' ');

    /// <summary>What someone copied: mostly short, some links and code, now and then a whole page.</summary>
    public static List<string> Texts(int count)
    {
        var random = new Random(20261224);
        var texts = new List<string>(count);
        for (int i = 0; i < count; i++)
        {
            int kind = random.Next(100);
            var text = new StringBuilder();
            if (kind < 12)
                text.Append("https://www.").Append(Word(random)).Append(".example/").Append(Word(random)).Append('/').Append(random.Next(1_000_000));
            else
            {
                int words = kind < 70 ? random.Next(1, 15) : kind < 97 ? random.Next(15, 120) : random.Next(400, 2000);
                for (int word = 0; word < words; word++)
                {
                    if (word > 0)
                        text.Append(word % 12 == 0 ? ".\n" : " ");
                    text.Append(random.Next(3) == 0 ? Common[random.Next(Common.Length)] : Word(random));
                }
            }

            texts.Add(text.Append(' ').Append(i).ToString());
        }

        return texts;
    }

    private static string Word(Random random)
    {
        var word = string.Concat(Enumerable.Range(0, random.Next(2, 5)).Select(_ => Syllables[random.Next(Syllables.Length)]));
        return random.Next(5) == 0 ? char.ToUpperInvariant(word[0]) + word[1..] : word;
    }

    /// <summary>A screenshot: windows with lines of something like text, and a photo.</summary>
    public static Picture Screenshot(int width, int height)
    {
        var random = new Random(7);
        var pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                Set(x, y, (byte)(30 + 40 * y / height), (byte)(60 + 50 * x / width), 90);
        for (int window = 0; window < 6; window++)
        {
            int left = random.Next(width * 2 / 3), top = random.Next(height * 2 / 3), right = Math.Min(width, left + width / 3), bottom = Math.Min(height, top + height / 2);
            for (int y = top; y < bottom; y++)
                for (int x = left; x < right; x++)
                    Set(x, y, 250, 250, 252);
            for (int line = top + 40; line + 14 < bottom; line += 24)
                for (int x = left + 20; x + 9 < right - random.Next(200); x += 9)
                {
                    int shape = random.Next(6) == 0 ? 0 : random.Next();
                    for (int bit = 0; bit < 30; bit++)
                        if ((shape >> bit & 1) != 0)
                            for (int part = 0; part < 2; part++)
                                Set(x + bit % 6, line + bit / 6 * 2 + part, (byte)(40 + shape % 60), 40, 45);
                }
        }

        for (int y = height / 2; y < height * 9 / 10; y++)
            for (int x = width / 2; x < width * 9 / 10; x++)
            {
                double wave = Math.Sin(x / 57.0) * Math.Cos(y / 41.0) * 60;
                Set(x, y, (byte)(120 + wave + random.Next(9)), (byte)(140 + wave / 2 + random.Next(9)), (byte)(110 - wave + random.Next(9)));
            }

        return new Picture(width, height, pixels);

        void Set(int x, int y, byte blue, byte green, byte red)
        {
            int at = (y * width + x) * 4;
            (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = (blue, green, red, 255);
        }
    }
}
