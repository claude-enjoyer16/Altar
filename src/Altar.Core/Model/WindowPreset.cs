namespace Altar.Core.Model;

public sealed class WindowPreset
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public int Width { get; set; } = 1020;
    public int Height { get; set; } = 700;

    public int? X { get; set; }
    public int? Y { get; set; }

    public bool HasPosition => X is not null && Y is not null;

    public const int MinSize = 200, MaxSize = 10000;

    public string Summary => $"{Width}×{Height}" + (HasPosition ? $" at {X}, {Y}" : " (size only)");

    public override string ToString() => $"Preset '{Name}' {Summary}";

    public WindowPlacement PlaceFrom(WindowPlacement? current, WindowPlacement workArea)
    {
        if (HasPosition) return new WindowPlacement(X!.Value, Y!.Value, Width, Height);
        if (current is { } c) return new WindowPlacement(c.X, c.Y, Width, Height);
        return new WindowPlacement(workArea.X + (workArea.Width - Width) / 2, workArea.Y + (workArea.Height - Height) / 2, Width, Height);
    }
}
