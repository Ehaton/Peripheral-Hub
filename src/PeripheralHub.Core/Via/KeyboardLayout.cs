namespace PeripheralHub.Core.Via;

/// <summary>
/// A physical key: its matrix position plus where to draw it, in key units (1u = one letter key).
/// <paramref name="Encoder"/> is set when the key is a knob's push switch; the knob's turn actions
/// are stored separately under that encoder index.
/// </summary>
public sealed record KeyPosition(int Row, int Col, double X, double Y, double Width, int? Encoder = null);

/// <summary>Physical layout and matrix size of a VIA keyboard.</summary>
public sealed record KeyboardLayout(int Rows, int Cols, IReadOnlyList<KeyPosition> Keys)
{
    const int MaxRows = 12, MaxCols = 24;

    public int EncoderCount => Keys.Count(k => k.Encoder != null);

    /// <summary>
    /// Builds a hand-written layout: each row is a list of (matrix row, matrix col, width) with
    /// optional gaps (null entries advance by their width). Used for known devices whose matrix
    /// wiring doesn't follow the physical rows.
    /// </summary>
    public static KeyboardLayout Define(int rows, int cols, params (int Row, int Col, double Width, int? Encoder)?[][] physicalRows)
    {
        var keys = new List<KeyPosition>();
        for (int y = 0; y < physicalRows.Length; y++)
        {
            double x = 0;
            foreach (var entry in physicalRows[y])
            {
                if (entry is { } key) keys.Add(new KeyPosition(key.Row, key.Col, x, y, key.Width, key.Encoder));
                x += entry?.Width ?? 0.5;   // null = half-unit gap
            }
        }
        return new KeyboardLayout(rows, cols, keys);
    }

    /// <summary>
    /// Works out the matrix size without a VIA definition file. VIA can read keycodes either by
    /// (layer, row, col) or from the flat keymap store at offset (layer*rows*cols + row*cols + col)*2,
    /// so the column count is the stride that makes both agree, and the row count is where layer 1 starts.
    /// </summary>
    public static (int Rows, int Cols)? DetectMatrix(ViaKeyboard via)
    {
        var flat = via.GetKeymapBuffer(0, 2 * MaxRows * MaxCols * 2);
        ushort Flat(int index) => (ushort)(flat[index * 2] << 8 | flat[index * 2 + 1]);

        var probes = new Dictionary<(int, int, int), ushort>();
        ushort Probe(int layer, int row, int col) =>
            probes.TryGetValue((layer, row, col), out var k) ? k : probes[(layer, row, col)] = via.GetKeycode(layer, row, col);

        // Rows 1-3 hold letters on any layout, so their keycodes are distinctive.
        int bestCols = 0, bestScore = 0;
        for (int cols = 4; cols <= MaxCols; cols++)
        {
            int score = 0;
            for (int row = 1; row <= 3; row++)
                for (int col = 0; col < Math.Min(cols, 6); col++)
                {
                    ushort direct = Probe(0, row, col);
                    ushort viaFlat = Flat(row * cols + col);
                    if (direct != viaFlat) score -= 2;
                    else if (direct > Keycodes.Transparent) score++;
                }
            if (score > bestScore) (bestCols, bestScore) = (cols, score);
        }
        if (bestCols == 0) return null;

        // Layer 1 row 0 starts right after layer 0 in the flat store.
        int bestRows = 0;
        bestScore = 0;
        for (int rows = 1; rows <= MaxRows; rows++)
        {
            int score = 0;
            for (int col = 0; col < bestCols; col++)
            {
                ushort direct = Probe(1, 0, col);
                ushort viaFlat = Flat(rows * bestCols + col);
                if (direct != viaFlat) score -= 2;
                else if (direct != Keycodes.None) score++;
            }
            if (score > bestScore) (bestRows, bestScore) = (rows, score);
        }
        return bestRows == 0 ? null : (bestRows, bestCols);
    }

    /// <summary>
    /// Builds a drawable layout from the default (layer 0) keycodes: each matrix row is a physical row,
    /// keys in column order, with standard widths for the wide keys. Positions with no keycode are
    /// treated as unpopulated.
    /// </summary>
    public static KeyboardLayout FromKeycodes(int rows, int cols, Func<int, int, ushort> layer0)
    {
        const double RowWidth = 15;   // a 60% board is 15 units wide
        var keys = new List<KeyPosition>();
        int y = 0;
        for (int r = 0; r < rows; r++)
        {
            var row = Enumerable.Range(0, cols).Where(c => layer0(r, c) != Keycodes.None).ToList();
            if (row.Count == 0) continue;

            var widths = row.Select(c => WidthOf(layer0(r, c))).ToList();
            int spaceIndex = row.FindIndex(c => layer0(r, c) == 0x2C);
            if (spaceIndex >= 0 && row.Count > 1)
            {
                // Bottom row: the space bar is 6.25u and the other keys share what's left evenly.
                double each = (RowWidth - 6.25) / (row.Count - 1);
                for (int i = 0; i < widths.Count; i++) widths[i] = i == spaceIndex ? 6.25 : each;
            }

            double x = 0;
            for (int i = 0; i < row.Count; i++)
            {
                keys.Add(new KeyPosition(r, row[i], x, y, widths[i]));
                x += widths[i];
            }
            y++;
        }
        return new KeyboardLayout(rows, cols, keys);
    }

    static double WidthOf(ushort keycode) => keycode switch
    {
        0x2A => 2,      // Backspace
        0x2B => 1.5,    // Tab
        0x31 => 1.5,    // Backslash
        0x39 => 1.75,   // Caps Lock
        0x28 => 2.25,   // Enter
        0xE1 => 2.25,   // Left Shift
        0xE5 => 2.75,   // Right Shift
        0x2C => 6.25,   // Space
        _ => 1,
    };
}
