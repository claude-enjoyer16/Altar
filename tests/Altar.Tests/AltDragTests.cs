using Altar.Core.Tracking;

namespace Altar.Tests;

public class AltDragTests
{
    private static readonly Rect Win = Rect.FromXywh(100, 100, 300, 300);

    [Theory]
    [InlineData(110, 110, Edges.Left | Edges.Top)]
    [InlineData(250, 110, Edges.Top)]
    [InlineData(390, 110, Edges.Right | Edges.Top)]
    [InlineData(110, 250, Edges.Left)]
    [InlineData(390, 250, Edges.Right)]
    [InlineData(110, 390, Edges.Left | Edges.Bottom)]
    [InlineData(250, 390, Edges.Bottom)]
    [InlineData(390, 390, Edges.Right | Edges.Bottom)]
    [InlineData(240, 240, Edges.Left | Edges.Top)]
    [InlineData(260, 260, Edges.Right | Edges.Bottom)]
    public void ResizeGrid_MatchesAltDrag(int x, int y, Edges expected) =>
        Assert.Equal(expected, AltDragMath.ResizeEdgesAt(Win, x, y));

    [Fact]
    public void Move_ShiftsWholeRect() =>
        Assert.Equal(Rect.FromXywh(130, 80, 300, 300), AltDragMath.Move(Win, 30, -20));

    [Fact]
    public void Resize_MovesOnlyGrabbedEdges()
    {
        var r = AltDragMath.Resize(Win, Edges.Left | Edges.Bottom, -50, 40);
        Assert.Equal(new Rect(50, 100, 400, 440), r);
    }

    [Fact]
    public void Resize_NeverBelowMinimum_AndOppositeEdgeStays()
    {
        var r = AltDragMath.Resize(Win, Edges.Left | Edges.Top, 1000, 1000);
        Assert.Equal(AltDragMath.MinWidth, r.Width);
        Assert.Equal(AltDragMath.MinHeight, r.Height);
        Assert.Equal(Win.Right, r.Right);
        Assert.Equal(Win.Bottom, r.Bottom);
    }

    [Fact]
    public void SnapMove_SideBySide_WithAnotherClient()
    {
        var other = Rect.FromXywh(0, 100, 765, 503);
        var dragged = Rect.FromXywh(780, 110, 765, 503);
        var snapped = AltDragMath.SnapMove(dragged, new[] { other }, 20);
        Assert.Equal(765, snapped.Left);
        Assert.Equal(100, snapped.Top);
    }

    [Fact]
    public void SnapMove_FartherThanThreshold_DoesNothing()
    {
        var other = Rect.FromXywh(0, 100, 765, 503);
        var dragged = Rect.FromXywh(800, 140, 765, 503);
        Assert.Equal(dragged, AltDragMath.SnapMove(dragged, new[] { other }, 20));
    }

    [Fact]
    public void SnapMove_IgnoresWindowsFarAwayOnTheOtherAxis()
    {
        var farAbove = Rect.FromXywh(0, -2000, 765, 503);
        var dragged = Rect.FromXywh(770, 100, 765, 503);
        Assert.Equal(dragged, AltDragMath.SnapMove(dragged, new[] { farAbove }, 20));
    }

    [Fact]
    public void SnapMove_ToScreenEdge()
    {
        var workArea = new Rect(0, 0, 2560, 1400);
        var dragged = Rect.FromXywh(12, 1400 - 503 - 8, 765, 503);
        var snapped = AltDragMath.SnapMove(dragged, new[] { workArea }, 20);
        Assert.Equal(0, snapped.Left);
        Assert.Equal(1400, snapped.Bottom);
    }

    [Fact]
    public void SnapMove_PicksNearestEdge()
    {
        var a = Rect.FromXywh(0, 0, 500, 500);
        var b = Rect.FromXywh(0, 0, 515, 500);
        var dragged = Rect.FromXywh(510, 0, 300, 300);
        Assert.Equal(515, AltDragMath.SnapMove(dragged, new[] { a, b }, 20).Left);
    }

    [Fact]
    public void SnapResize_OnlyTheGrabbedEdgeSnaps()
    {
        var other = Rect.FromXywh(800, 0, 400, 1000);
        var r = new Rect(100, 100, 790, 500);
        var snapped = AltDragMath.SnapResize(r, Edges.Right, new[] { other }, 20);
        Assert.Equal(new Rect(100, 100, 800, 500), snapped);
        Assert.Equal(r, AltDragMath.SnapResize(r, Edges.Left, new[] { other }, 20));
    }
}
