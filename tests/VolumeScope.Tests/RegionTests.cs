using VolumeScope.Core.Geometry;
using VolumeScope.Core.Measurement;
using VolumeScope.Core.Volumes;

namespace VolumeScope.Tests;

public class RegionTests
{
    /// <summary>値が 0 の中に、値 100 の直方体を 1 つ置いたボリューム</summary>
    private static Volume Box(int w, int h, int d, (int X0, int X1, int Y0, int Y1, int Z0, int Z1) box, double spacing = 1)
    {
        var data = new short[w * h * d];
        for (int z = box.Z0; z <= box.Z1; z++)
            for (int y = box.Y0; y <= box.Y1; y++)
                for (int x = box.X0; x <= box.X1; x++)
                    data[(z * w * h) + (y * w) + x] = 100;
        return new Volume(w, h, d, data, new VolumeGeometry(Vec3.Zero, Vec3.UnitX, Vec3.UnitY, Vec3.UnitZ, spacing, spacing, spacing * 2));
    }

    [Fact]
    public void 直方体の中から広げると_直方体のボクセルだけが入る()
    {
        var v = Box(20, 20, 10, (3, 8, 4, 12, 2, 5));
        var r = RegionGrowing.GrowRange(v, 5, 6, 3, 50, 150);
        Assert.Equal(6 * 9 * 4, r.VoxelCount);
        Assert.Equal(6 * 9 * 4 * 2 / 1000.0, r.VolumeMl, 9); // ボクセル 1×1×2 mm
        Assert.Equal(100, r.MeanHu, 9);
        Assert.Equal(0, r.StandardDeviationHu, 9);
        Assert.Equal(new Vec3(6, 9, 8), r.SizeMm);
        Assert.False(r.HitLimit);
    }

    [Fact]
    public void 範囲の外のシードからは広がらない_斜めの隣にはつながらない()
    {
        var v = Box(10, 10, 10, (2, 3, 2, 3, 2, 3));
        Assert.Equal(0, RegionGrowing.GrowRange(v, 0, 0, 0, 50, 150).VoxelCount);
        // 角だけで接する（斜めの）ボクセルは別の塊として扱う
        v.Data[(4 * 100) + (4 * 10) + 4] = 100;
        Assert.Equal(8, RegionGrowing.GrowRange(v, 2, 2, 2, 50, 150).VoxelCount);
    }

    [Fact]
    public void 広がりすぎたら途中で止めて知らせる()
    {
        var v = Box(20, 20, 20, (0, 19, 0, 19, 0, 19));
        var r = RegionGrowing.GrowRange(v, 10, 10, 10, 50, 150, maxFraction: 0.1);
        Assert.True(r.HitLimit);
        Assert.Equal(800, r.VoxelCount);
    }

    [Fact]
    public void 見本の肺結節を測ると_直径12mmの球の体積になる()
    {
        var v = DemoPhantom.Create(spacing: 1);
        // 見本は境目をぼかしている（結節 60 HU → 肺 約 −850 HU がなだらかにつながる）。
        // 本当の境目は両者の中間（約 −400 HU）なので、許容幅を 450 HU にすると縁まで入る。
        var r = RegionGrowing.Grow(v, DemoPhantom.NoduleCenter, tolerance: 450);
        Assert.NotNull(r);
        // 許容幅が狭いと、ぼやけた縁を含まないので小さめに出る
        Assert.True(RegionGrowing.Grow(v, DemoPhantom.NoduleCenter, tolerance: 150)!.VolumeMl < r.VolumeMl);
        double expected = Math.PI / 6 * Math.Pow(DemoPhantom.NoduleDiameterMm, 3) / 1000; // 0.905 mL
        Assert.InRange(r.VolumeMl, expected * 0.85, expected * 1.15);
        Assert.InRange(r.EquivalentDiameterMm, 11, 13);
        Assert.False(r.HitLimit);
    }

    [Fact]
    public void シードがボリュームの外なら_null()
    {
        var v = Box(5, 5, 5, (1, 2, 1, 2, 1, 2));
        Assert.Null(RegionGrowing.Grow(v, new Vec3(100, 0, 0), 50));
    }
}
