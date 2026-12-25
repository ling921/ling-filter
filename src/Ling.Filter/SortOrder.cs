using System.Text;

namespace Ling.Filter;

/// <summary>
/// Represents a single sort criterion consisting of a field name (or alias) and a sort direction.
/// </summary>
/// <param name="Field">The sort field name or alias.</param>
/// <param name="Descending">Whether to sort in descending order (<see langword="true"/>) or ascending order (<see langword="false"/>).</param>
public readonly record struct SortItem(string Field, bool Descending = false)
{
    /// <summary>
    /// Implicitly converts a <c>(Field, Descending)</c> value tuple into a <see cref="SortItem"/>.
    /// </summary>
    /// <param name="item">The sort field and direction tuple.</param>
    public static implicit operator SortItem((string Field, bool Descending) item) => new(item.Field, item.Descending);

    /// <summary>
    /// Formats this sort item as a canonical sort segment (<c>"Field desc"</c> or <c>"Field asc"</c>).
    /// </summary>
    /// <returns>The formatted sort expression segment.</returns>
    public override string ToString() =>
        string.IsNullOrWhiteSpace(Field)
            ? string.Empty
            : Descending
                ? $"{Field.Trim()} desc"
                : $"{Field.Trim()} asc";
}

/// <summary>
/// Provides a fluent, zero-cognitive-load builder and zero-allocation parser for single-field and multi-field
/// <see cref="ISortable{TEntity}.SortBy"/> expressions.
/// <para>
/// Supported <c>SortBy</c> expression formats:
/// <list type="bullet">
/// <item><description>SQL / OData style: <c>"status asc, createdAt desc"</c></description></item>
/// <item><description>Prefix sign style: <c>"-createdAt, +id"</c> or <c>"-createdAt, id"</c></description></item>
/// <item><description>Colon style: <c>"status:asc, createdAt:desc"</c></description></item>
/// </list>
/// Instances of <see cref="SortOrder"/> implicitly convert to <see cref="string"/> so they can be assigned directly to <see cref="ISortable{TEntity}.SortBy"/>.
/// </para>
/// </summary>
public readonly struct SortOrder : IEquatable<SortOrder>
{
    private readonly string? _value;

    private SortOrder(string? value)
    {
        _value = value;
    }

    /// <summary>
    /// Gets an empty <see cref="SortOrder"/> representing no sort criteria.
    /// </summary>
    public static SortOrder Empty => default;

    /// <summary>
    /// Gets the canonical sort expression string (empty string when <see cref="IsEmpty"/> is <see langword="true"/>).
    /// </summary>
    public string Value => _value ?? string.Empty;

    /// <summary>
    /// Gets a value indicating whether this <see cref="SortOrder"/> contains no sort segments.
    /// </summary>
    public bool IsEmpty => string.IsNullOrEmpty(_value);

    /// <summary>
    /// Starts a sort order with an ascending sort on <paramref name="field"/>.
    /// </summary>
    /// <param name="field">The sort field name or alias.</param>
    /// <returns>A <see cref="SortOrder"/> sorting by <paramref name="field"/> ascending.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="field"/> is null, whitespace, or not a valid field identifier.</exception>
    public static SortOrder Asc(string field) => Field(field, descending: false);

    /// <summary>
    /// Starts a sort order with a descending sort on <paramref name="field"/>.
    /// </summary>
    /// <param name="field">The sort field name or alias.</param>
    /// <returns>A <see cref="SortOrder"/> sorting by <paramref name="field"/> descending.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="field"/> is null, whitespace, or not a valid field identifier.</exception>
    public static SortOrder Desc(string field) => Field(field, descending: true);

    /// <summary>
    /// Starts a sort order on <paramref name="field"/> with the specified direction.
    /// </summary>
    /// <param name="field">The sort field name or alias.</param>
    /// <param name="descending">Whether to sort in descending order.</param>
    /// <returns>A <see cref="SortOrder"/> for <paramref name="field"/>.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="field"/> is null, whitespace, or not a valid field identifier.</exception>
    public static SortOrder Field(string field, bool descending = false)
    {
        var validated = ValidateSingleFieldArgument(field, nameof(field));
        return new SortOrder(descending ? $"{validated} desc" : $"{validated} asc");
    }

    /// <summary>
    /// Appends a secondary ascending sort on <paramref name="field"/>.
    /// </summary>
    /// <param name="field">The secondary sort field name or alias.</param>
    /// <returns>A new <see cref="SortOrder"/> with <paramref name="field"/> appended ascending.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="field"/> is null, whitespace, or not a valid field identifier.</exception>
    public SortOrder ThenAsc(string field) => Then(field, descending: false);

    /// <summary>
    /// Appends a secondary descending sort on <paramref name="field"/>.
    /// </summary>
    /// <param name="field">The secondary sort field name or alias.</param>
    /// <returns>A new <see cref="SortOrder"/> with <paramref name="field"/> appended descending.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="field"/> is null, whitespace, or not a valid field identifier.</exception>
    public SortOrder ThenDesc(string field) => Then(field, descending: true);

    /// <summary>
    /// Appends a secondary sort on <paramref name="field"/> with the specified direction.
    /// </summary>
    /// <param name="field">The secondary sort field name or alias.</param>
    /// <param name="descending">Whether to sort in descending order.</param>
    /// <returns>A new <see cref="SortOrder"/> with <paramref name="field"/> appended.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="field"/> is null, whitespace, or not a valid field identifier.</exception>
    public SortOrder Then(string field, bool descending = false)
    {
        var validated = ValidateSingleFieldArgument(field, nameof(field));
        var segment = descending ? $"{validated} desc" : $"{validated} asc";
        return IsEmpty ? new SortOrder(segment) : new SortOrder($"{_value}, {segment}");
    }

    /// <summary>
    /// Builds a single canonical <see cref="SortOrder"/> from an array of <c>(Field, Descending)</c> tuples.
    /// </summary>
    /// <param name="items">The ordered sort tuples.</param>
    /// <returns>A combined <see cref="SortOrder"/>, or <see cref="Empty"/> when <paramref name="items"/> is empty.</returns>
    /// <exception cref="ArgumentException">Thrown when any tuple contains an invalid field name.</exception>
    public static SortOrder From(params (string Field, bool Descending)[]? items)
    {
        if (items is null || items.Length == 0)
        {
            return Empty;
        }

        var sb = new StringBuilder(items.Length * 16);
        for (var i = 0; i < items.Length; i++)
        {
            var validated = ValidateSingleFieldArgument(items[i].Field, nameof(items));
            if (i > 0)
            {
                sb.Append(", ");
            }

            sb.Append(validated).Append(items[i].Descending ? " desc" : " asc");
        }

        return new SortOrder(sb.ToString());
    }

    /// <summary>
    /// Builds a single canonical <see cref="SortOrder"/> from an array of <see cref="SortItem"/> elements.
    /// </summary>
    /// <param name="items">The ordered <see cref="SortItem"/> elements.</param>
    /// <returns>A combined <see cref="SortOrder"/>, or <see cref="Empty"/> when <paramref name="items"/> is empty.</returns>
    /// <exception cref="ArgumentException">Thrown when any item contains an invalid field name.</exception>
    public static SortOrder From(params SortItem[]? items)
    {
        if (items is null || items.Length == 0)
        {
            return Empty;
        }

        var sb = new StringBuilder(items.Length * 16);
        for (var i = 0; i < items.Length; i++)
        {
            var validated = ValidateSingleFieldArgument(items[i].Field, nameof(items));
            if (i > 0)
            {
                sb.Append(", ");
            }

            sb.Append(validated).Append(items[i].Descending ? " desc" : " asc");
        }

        return new SortOrder(sb.ToString());
    }

    /// <summary>
    /// Builds a single canonical <see cref="SortOrder"/> from a sequence of <see cref="SortItem"/> elements
    /// (such as a deserialized frontend table sort list).
    /// </summary>
    /// <param name="items">The ordered <see cref="SortItem"/> sequence, or <see langword="null"/>.</param>
    /// <returns>A combined <see cref="SortOrder"/>, or <see cref="Empty"/> when <paramref name="items"/> is null or empty.</returns>
    /// <exception cref="ArgumentException">Thrown when any item contains an invalid field name.</exception>
    public static SortOrder From(IEnumerable<SortItem>? items)
    {
        if (items is null)
        {
            return Empty;
        }

        StringBuilder? sb = null;
        foreach (var item in items)
        {
            var validated = ValidateSingleFieldArgument(item.Field, nameof(items));
            if (sb is null)
            {
                sb = new StringBuilder(32);
            }
            else
            {
                sb.Append(", ");
            }

            sb.Append(validated).Append(item.Descending ? " desc" : " asc");
        }

        return sb is null ? Empty : new SortOrder(sb.ToString());
    }

    /// <summary>
    /// Parses and validates a raw <paramref name="expression"/> into an ordered list of <see cref="SortItem"/> entries.
    /// </summary>
    /// <param name="expression">The sort expression string to parse, or <see langword="null"/>.</param>
    /// <param name="defaultDescending">The fallback direction applied when <paramref name="expression"/> is a single bare field name.</param>
    /// <returns>A read-only list of parsed <see cref="SortItem"/> entries.</returns>
    /// <exception cref="FormatException">Thrown when <paramref name="expression"/> contains malformed sort syntax.</exception>
    public static IReadOnlyList<SortItem> Parse(string? expression, bool defaultDescending = false)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return Array.Empty<SortItem>();
        }

        var results = new List<SortItem>(2);
        var enumerator = Enumerate(expression, defaultDescending);
        while (enumerator.MoveNext())
        {
            var seg = enumerator.Current;
            results.Add(new SortItem(seg.FieldString, seg.Descending));
        }

        return results;
    }

    /// <summary>
    /// Attempts to parse a raw <paramref name="expression"/> into an ordered list of <see cref="SortItem"/> entries without throwing.
    /// </summary>
    /// <param name="expression">The sort expression string to parse, or <see langword="null"/>.</param>
    /// <param name="items">When this method returns <see langword="true"/>, contains the parsed <see cref="SortItem"/> list.</param>
    /// <param name="defaultDescending">The fallback direction applied when <paramref name="expression"/> is a single bare field name.</param>
    /// <returns><see langword="true"/> if <paramref name="expression"/> is null, empty, or valid sort syntax; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse(string? expression, out IReadOnlyList<SortItem> items, bool defaultDescending = false)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            items = Array.Empty<SortItem>();
            return true;
        }

        var list = new List<SortItem>(2);
        var hasComma = expression!.IndexOf(',') >= 0;
        var index = 0;
        var length = expression.Length;
        var expectAfterComma = false;

        if (!hasComma)
        {
            TrimBounds(expression, 0, length, out var start, out var end);
            if (start >= end)
            {
                items = Array.Empty<SortItem>();
                return true;
            }

            if (!TryParseSegment(expression, start, end, defaultDescending, out var singleSeg, out _))
            {
                items = Array.Empty<SortItem>();
                return false;
            }

            list.Add(new SortItem(singleSeg.FieldString, singleSeg.Descending));
            items = list;
            return true;
        }

        while (true)
        {
            if (index >= length)
            {
                if (expectAfterComma)
                {
                    items = Array.Empty<SortItem>();
                    return false;
                }

                break;
            }

            var commaIdx = expression.IndexOf(',', index);
            int segStart;
            int segEnd;
            if (commaIdx >= 0)
            {
                segStart = index;
                segEnd = commaIdx;
                index = commaIdx + 1;
                expectAfterComma = true;
            }
            else
            {
                segStart = index;
                segEnd = length;
                index = length;
                expectAfterComma = false;
            }

            TrimBounds(expression, segStart, segEnd, out var trimmedStart, out var trimmedEnd);
            if (trimmedStart >= trimmedEnd ||
                !TryParseSegment(expression, trimmedStart, trimmedEnd, bareDefaultDescending: false, out var seg, out _))
            {
                items = Array.Empty<SortItem>();
                return false;
            }

            list.Add(new SortItem(seg.FieldString, seg.Descending));
        }

        items = list;
        return true;
    }

    /// <summary>
    /// Creates a zero-allocation value-type enumerator over the sort segments in <paramref name="expression"/>.
    /// Used directly by source-generated <see cref="ISortable{TEntity}.ApplySort"/> implementations.
    /// </summary>
    /// <param name="expression">The sort expression string to enumerate.</param>
    /// <param name="defaultDescending">The fallback direction applied when <paramref name="expression"/> is a single bare field name.</param>
    /// <returns>A stack-allocated <see cref="SortSegmentEnumerator"/>.</returns>
    public static SortSegmentEnumerator Enumerate(string? expression, bool defaultDescending = false) =>
        new(expression, defaultDescending);

    /// <summary>
    /// Implicitly converts a <see cref="SortOrder"/> into its canonical <see cref="string"/> representation.
    /// </summary>
    /// <param name="order">The sort order instance.</param>
    public static implicit operator string(SortOrder order) => order.Value;

    /// <inheritdoc/>
    public bool Equals(SortOrder other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is SortOrder other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);

    /// <inheritdoc/>
    public override string ToString() => Value;

    /// <summary>
    /// Determines whether two <see cref="SortOrder"/> values are equal.
    /// </summary>
    public static bool operator ==(SortOrder left, SortOrder right) => left.Equals(right);

    /// <summary>
    /// Determines whether two <see cref="SortOrder"/> values are not equal.
    /// </summary>
    public static bool operator !=(SortOrder left, SortOrder right) => !left.Equals(right);

    private static string ValidateSingleFieldArgument(string field, string paramName)
    {
        if (string.IsNullOrWhiteSpace(field))
        {
            throw new ArgumentException("Sort field name cannot be null or whitespace.", paramName);
        }

        TrimBounds(field, 0, field.Length, out var start, out var end);
        if (!IsValidFieldIdentifier(field, start, end, out var errorReason))
        {
            throw new ArgumentException($"Invalid sort field '{field}': {errorReason}", paramName);
        }

        return start == 0 && end == field.Length ? field : field.Substring(start, end - start);
    }

    internal static void TrimBounds(string source, int start, int end, out int trimmedStart, out int trimmedEnd)
    {
        while (start < end && char.IsWhiteSpace(source[start]))
        {
            start++;
        }

        while (end > start && char.IsWhiteSpace(source[end - 1]))
        {
            end--;
        }

        trimmedStart = start;
        trimmedEnd = end;
    }

    internal static bool TryParseSegment(
        string source,
        int start,
        int end,
        bool bareDefaultDescending,
        out SortSegment segment,
        out string? errorMessage)
    {
        segment = default;

        var firstChar = source[start];
        var hasSignPrefix = firstChar is '+' or '-';
        var signDescending = firstChar == '-';

        if (hasSignPrefix)
        {
            start++;
            if (start >= end)
            {
                errorMessage = $"missing field name after '{firstChar}' prefix.";
                return false;
            }

            if (char.IsWhiteSpace(source[start]))
            {
                errorMessage = $"unexpected whitespace immediately after '{firstChar}' prefix.";
                return false;
            }
        }

        // Scan for first ':' or whitespace separator
        var sepIndex = -1;
        var isColonSep = false;
        for (var i = start; i < end; i++)
        {
            var ch = source[i];
            if (ch == ':')
            {
                sepIndex = i;
                isColonSep = true;
                break;
            }

            if (char.IsWhiteSpace(ch))
            {
                sepIndex = i;
                isColonSep = false;
                break;
            }
        }

        int fieldStart;
        int fieldEnd;
        bool descending;

        if (sepIndex < 0)
        {
            fieldStart = start;
            fieldEnd = end;
            descending = hasSignPrefix ? signDescending : bareDefaultDescending;
        }
        else
        {
            if (hasSignPrefix)
            {
                errorMessage = "cannot combine '+'/'-' prefix with an explicit direction suffix.";
                return false;
            }

            fieldStart = start;
            fieldEnd = sepIndex;

            var dirStart = sepIndex + 1;
            if (!isColonSep)
            {
                while (dirStart < end && char.IsWhiteSpace(source[dirStart]))
                {
                    dirStart++;
                }
            }

            if (!TryParseDirectionKeyword(source, dirStart, end, out descending))
            {
                var badDir = source.Substring(dirStart, end - dirStart);
                errorMessage = $"expected direction 'asc' or 'desc' but found '{badDir}'.";
                return false;
            }
        }

        if (!IsValidFieldIdentifier(source, fieldStart, fieldEnd, out var idError))
        {
            errorMessage = idError;
            return false;
        }

        segment = new SortSegment(source, fieldStart, fieldEnd - fieldStart, descending);
        errorMessage = null;
        return true;
    }

    private static bool TryParseDirectionKeyword(string source, int start, int end, out bool descending)
    {
        var len = end - start;
        if (len == 3 && string.Compare(source, start, "asc", 0, 3, StringComparison.OrdinalIgnoreCase) == 0)
        {
            descending = false;
            return true;
        }

        if (len == 4 && string.Compare(source, start, "desc", 0, 4, StringComparison.OrdinalIgnoreCase) == 0)
        {
            descending = true;
            return true;
        }

        descending = false;
        return false;
    }

    private static bool IsValidFieldIdentifier(string source, int start, int end, out string? errorReason)
    {
        if (start >= end)
        {
            errorReason = "field name cannot be empty.";
            return false;
        }

        var first = source[start];
        if (!char.IsLetter(first) && first != '_')
        {
            errorReason = $"field name must start with a letter or '_', but started with '{first}'.";
            return false;
        }

        var prevSpecial = false;
        for (var i = start + 1; i < end; i++)
        {
            var ch = source[i];
            if (char.IsLetterOrDigit(ch) || ch == '_')
            {
                prevSpecial = false;
                continue;
            }

            if (ch is '.' or '-')
            {
                if (prevSpecial || i == end - 1)
                {
                    errorReason = $"malformed separator '{ch}' in field name.";
                    return false;
                }

                prevSpecial = true;
                continue;
            }

            errorReason = $"unexpected character '{ch}' in sort field name.";
            return false;
        }

        errorReason = null;
        return true;
    }

    /// <summary>
    /// Represents a zero-allocation slice of a parsed sort expression segment.
    /// </summary>
    public readonly struct SortSegment
    {
        private readonly string _source;
        private readonly int _offset;
        private readonly int _length;

        internal SortSegment(string source, int offset, int length, bool descending)
        {
            _source = source;
            _offset = offset;
            _length = length;
            Descending = descending;
        }

        /// <summary>
        /// Gets a value indicating whether this segment sorts in descending order.
        /// </summary>
        public bool Descending { get; }

        /// <summary>
        /// Allocates and returns the field name substring (used for error reporting or <see cref="Parse"/>).
        /// </summary>
        public string FieldString => _source is null ? string.Empty : _source.Substring(_offset, _length);

        /// <summary>
        /// Performs a zero-allocation case-insensitive comparison against a known sort key.
        /// </summary>
        /// <param name="expectedKey">The expected sort key.</param>
        /// <returns><see langword="true"/> if the segment field matches <paramref name="expectedKey"/> case-insensitively; otherwise, <see langword="false"/>.</returns>
        public bool FieldEquals(string expectedKey) =>
            _source is not null &&
            expectedKey is not null &&
            _length == expectedKey.Length &&
            string.Compare(_source, _offset, expectedKey, 0, _length, StringComparison.OrdinalIgnoreCase) == 0;
    }

    /// <summary>
    /// Zero-allocation stack enumerator over comma-separated segments of a <c>SortBy</c> expression.
    /// </summary>
    public struct SortSegmentEnumerator
    {
        private readonly string? _source;
        private readonly int _length;
        private readonly bool _defaultDescending;
        private readonly bool _hasComma;
        private int _index;
        private bool _expectAfterComma;
        private SortSegment _current;

        internal SortSegmentEnumerator(string? source, bool defaultDescending)
        {
            _source = source;
            _length = source?.Length ?? 0;
            _defaultDescending = defaultDescending;
            _hasComma = source is not null && source.IndexOf(',') >= 0;
            _index = 0;
            _expectAfterComma = false;
            _current = default;
        }

        /// <summary>
        /// Gets the current parsed <see cref="SortSegment"/>.
        /// </summary>
        public readonly SortSegment Current => _current;

        /// <summary>
        /// Advances to and validates the next sort segment in the expression.
        /// </summary>
        /// <returns><see langword="true"/> if another segment is available; otherwise, <see langword="false"/>.</returns>
        /// <exception cref="FormatException">Thrown when a segment in the sort expression is syntactically invalid.</exception>
        public bool MoveNext()
        {
            if (_source is null || _length == 0)
            {
                return false;
            }

            if (!_hasComma)
            {
                if (_index > 0)
                {
                    return false;
                }

                _index = _length;
                TrimBounds(_source, 0, _length, out var start, out var end);
                if (start >= end)
                {
                    return false;
                }

                if (!TryParseSegment(_source, start, end, _defaultDescending, out _current, out var singleErr))
                {
                    throw new FormatException($"Invalid sort expression '{_source}': {singleErr}");
                }

                return true;
            }

            if (_index >= _length)
            {
                if (_expectAfterComma)
                {
                    throw new FormatException($"Invalid sort expression '{_source}': empty sort segment after trailing comma.");
                }

                return false;
            }

            var commaIdx = _source.IndexOf(',', _index);
            int segStart;
            int segEnd;
            if (commaIdx >= 0)
            {
                segStart = _index;
                segEnd = commaIdx;
                _index = commaIdx + 1;
                _expectAfterComma = true;
            }
            else
            {
                segStart = _index;
                segEnd = _length;
                _index = _length;
                _expectAfterComma = false;
            }

            TrimBounds(_source, segStart, segEnd, out var trimmedStart, out var trimmedEnd);
            if (trimmedStart >= trimmedEnd)
            {
                throw new FormatException($"Invalid sort expression '{_source}': sort segment cannot be empty.");
            }

            if (!TryParseSegment(_source, trimmedStart, trimmedEnd, bareDefaultDescending: false, out _current, out var multiErr))
            {
                throw new FormatException($"Invalid sort expression '{_source}': {multiErr}");
            }

            return true;
        }
    }
}
