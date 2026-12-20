using System;
using System.Linq;
using RVTuk.Core.WallFinishes;
using Xunit;

namespace RVTuk.Core.Tests.WallFinishes;

public class ShaftWidthTests
{
    private const double Cm = 1 / 30.48;

    private static (double X, double Y)[] Rectangle(double w, double h, double degrees)
    {
        double a = degrees * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
        return new[] { (0.0, 0.0), (w, 0.0), (w, h), (0.0, h) }.Select(p => (p.Item1 * c - p.Item2 * s, p.Item1 * s + p.Item2 * c)).ToArray();
    }

    private static (double X, double Y)[] Edges((double X, double Y)[] p) =>
        p.Select((q, i) => (p[(i + 1) % p.Length].X - q.X, p[(i + 1) % p.Length].Y - q.Y)).ToArray();

    [Fact]
    public void ALongNarrowShaftIsAShaft()
    {
        var r = Rectangle(50 * Cm, 200 * Cm, 0);
        double w = ShaftWidth.Narrowest(r, Edges(r));
        Assert.Equal(50 * Cm, w, 6);
        Assert.True(ShaftWidth.IsShaft(w));
    }

    [Fact]
    public void ATurnedShaftIsMeasuredAcrossItsOwnSides()
    {
        var r = Rectangle(55 * Cm, 300 * Cm, 30);
        Assert.Equal(55 * Cm, ShaftWidth.Narrowest(r, Edges(r)), 6);
    }

    [Fact] public void SixtyCentimetresIsStillAShaft() => Assert.True(ShaftWidth.IsShaft(60 * Cm));

    [Fact]
    public void ARoomIsNotAShaft()
    {
        var r = Rectangle(61 * Cm, 61 * Cm, 0);
        Assert.False(ShaftWidth.IsShaft(ShaftWidth.Narrowest(r, Edges(r))));
    }
}
