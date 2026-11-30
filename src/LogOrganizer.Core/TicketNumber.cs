namespace LogOrganizer.Core;

public static class TicketNumber
{
    /// <summary>Longest accepted ticket number; the ticket box and paste cleaning share this.</summary>
    public const int MaxLength = 24;

    public static bool TryParse(string? value, out string ticketNumber)
    {
        ticketNumber = value ?? string.Empty;
        return value is { Length: > 0 } && value.All(static character => character is >= '0' and <= '9');
    }

    /// <summary>
    /// Cleans a value that arrived as a whole (a paste, a drop of text) before it reaches the box.
    /// Whitespace and invisible characters are dropped silently, so a number copied together with
    /// its line break or a stray space still lands; any other non-ASCII-digit character, or a
    /// result longer than <see cref="MaxLength"/>, is refused as a whole.
    /// </summary>
    public static PasteCleaning CleanPasted(string? raw)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return new PasteCleaning(PasteResult.Empty, string.Empty);
        }

        var digits = new System.Text.StringBuilder(raw.Length);
        foreach (var character in raw)
        {
            if (character is >= '0' and <= '9')
            {
                digits.Append(character);
            }
            else if (IsIgnorable(character))
            {
                // Dropped silently: a copied line ending, a trailing space, a zero-width mark.
            }
            else
            {
                return new PasteCleaning(PasteResult.ContainsNonDigit, string.Empty);
            }
        }

        if (digits.Length == 0)
        {
            return new PasteCleaning(PasteResult.Empty, string.Empty);
        }

        if (digits.Length > MaxLength)
        {
            return new PasteCleaning(PasteResult.TooLong, string.Empty);
        }

        return new PasteCleaning(PasteResult.Accepted, digits.ToString());
    }

    private static bool IsIgnorable(char character) =>
        char.IsWhiteSpace(character)
        || character is '\u200B' or '\u200C' or '\u200D' or '\uFEFF';

    /// <summary>
    /// Inserts cleaned paste digits at the caret, replacing the selection, and returns the merged
    /// value, or null when the result would exceed <see cref="MaxLength"/>.
    /// </summary>
    public static string? MergePaste(string current, int selectionStart, int selectionLength, string digits)
    {
        current ??= string.Empty;
        digits ??= string.Empty;

        var start = Math.Clamp(selectionStart, 0, current.Length);
        var length = Math.Clamp(selectionLength, 0, current.Length - start);
        var merged = current.Remove(start, length).Insert(start, digits);
        return merged.Length > MaxLength ? null : merged;
    }

    public enum PasteResult
    {
        Accepted,
        Empty,
        ContainsNonDigit,
        TooLong,
    }

    public readonly record struct PasteCleaning(PasteResult Result, string Digits)
    {
        public bool Accepted => Result == PasteResult.Accepted;
    }
}