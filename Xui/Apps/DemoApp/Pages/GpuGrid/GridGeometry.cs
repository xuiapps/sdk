using Xui.Core.Canvas;

namespace Xui.Apps.DemoApp.Pages.GpuGrid;

/// <summary>One overscanned viewport of deterministic, synthetic vehicle inventory.</summary>
internal sealed class GridGeometry
{
    internal const int CellWidth = 224, CellHeight = 32;
    internal const int BlockRows = 8, BlockColumns = 2;
    internal readonly AtlasSpriteBatch Sprites, Headers;
    internal readonly int FirstRow, FirstColumn, Rows, Columns;
    private static readonly string[] Titles = ["Part name", "Assembly", "Supplier", "Finish", "Part number", "Stock", "Storage bin", "Revision"];
    private static readonly string[] Prefixes = ["Vortex", "Left-hand", "Pulsar", "Twin-lobe", "Helical", "Quiet-run", "Split-ring", "Reverse"];
    private static readonly string[] Parts = ["sprocket carrier", "coolant knuckle", "idler sleeve", "torque coupler", "vacuum shuttle", "cam follower", "axle thimble", "bypass yoke"];
    private static readonly string[] Assemblies = ["Front differential", "Auxiliary cooling", "Timing drive", "Rear transaxle", "Variable intake", "Clutch housing"];
    private static readonly string[] Suppliers = ["Brindle & Pike", "Morrow Gearworks", "Kestrel Axle Co.", "Latchwell Foundry", "Oriole Motor Lab", "Venn Precision"];
    private static readonly string[] Finishes = ["Zinc-flake silver", "Black phosphate", "Satin ceramic", "Hard anodised", "Oil burnished", "Bare machined"];

    internal GridGeometry(GridAtlas atlas, int row, int column, int rows, int columns)
    {
        (FirstRow, FirstColumn, Rows, Columns) = (row, column, rows, columns);
        var body = new List<AtlasSprite>(checked(rows * columns * 18));
        var heading = new List<AtlasSprite>(columns * 14);
        Swatch(body, 0, CellHeight, columns * CellWidth, (rows + 1) * CellHeight, 22);
        Swatch(heading, 0, 0, columns * CellWidth, CellHeight, 22);
        for (int c = 0; c < columns; c++)
        {
            int x = c * CellWidth, field = (column + c) % Titles.Length;
            Swatch(heading, x, 0, x + CellWidth - 1, CellHeight - 1, 32);
            Label(heading, atlas, x, 0, Titles[field]);
            for (int r = 0; r < rows; r++)
            {
                int y = (r + 1) * CellHeight;
                Swatch(body, x, y, x + CellWidth - 1, y + CellHeight - 1, ((row + r) & 1) == 0 ? 2u : 12u);
                Label(body, atlas, x, y, Value(row + r, column + c));
            }
        }
        Sprites = new(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(body));
        Headers = new(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(heading));
    }

    private static string Value(int row, int column)
    {
        uint key = unchecked((uint)(row + 1) * 2654435761u + (uint)(column / Titles.Length) * 2246822519u);
        key ^= key >> 16;
        return (column % Titles.Length) switch
        {
            0 => $"{Prefixes[key % 8]} {Parts[(key >> 8) % 8]}",
            1 => Assemblies[key % (uint)Assemblies.Length],
            2 => Suppliers[(key >> 5) % (uint)Suppliers.Length],
            3 => Finishes[(key >> 9) % (uint)Finishes.Length],
            4 => FormattableString.Invariant($"VX-{row + 1:D6}-{key % 997:D3}"),
            5 => FormattableString.Invariant($"{key % 1864} units"),
            6 => FormattableString.Invariant($"Rack {(char)('A' + key % 26)} / bin {key % 73:D2}"),
            _ => FormattableString.Invariant($"Rev {(char)('A' + key % 12)}-{1 + key % 7}")
        };
    }

    private static void Swatch(List<AtlasSprite> batch, int x, int y, int right, int bottom, uint u) =>
        batch.Add(new(x, y, right, bottom, u, GridAtlas.SwatchY + 2, u + 3, GridAtlas.SwatchY + 5));

    private static void Label(List<AtlasSprite> batch, GridAtlas atlas, int x, int y, string label)
    {
        float pen = x + 7;
        foreach (char ch in label)
        {
            int id = ch - GridAtlas.FirstCharacter;
            if (pen + GridAtlas.TileWidth / 2 > x + CellWidth) break;
            uint u = (uint)(id % GridAtlas.Columns * GridAtlas.TileWidth);
            uint v = (uint)(id / GridAtlas.Columns * GridAtlas.TileHeight);
            if (ch != ' ') batch.Add(new(pen, y + 4, pen + GridAtlas.TileWidth / 2, y + 4 + GridAtlas.TileHeight / 2,
                u, v, u + GridAtlas.TileWidth, v + GridAtlas.TileHeight));
            pen += atlas.Advances[id];
        }
    }
}
