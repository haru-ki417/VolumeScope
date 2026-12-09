using System.Collections;
using VolumeScope.Core.Geometry;
using VolumeScope.Core.Volumes;

namespace VolumeScope.Core.Measurement;

/// <summary>シードからつながった領域の計測結果</summary>
/// <param name="VoxelCount">領域のボクセル数</param>
/// <param name="VolumeMl">体積（mL = cm³）</param>
/// <param name="MeanHu">CT 値の平均</param>
/// <param name="StandardDeviationHu">CT 値の標準偏差</param>
/// <param name="SizeMm">領域を囲む箱の大きさ（画像の行・列・スライスの向き、mm）</param>
/// <param name="Lower">含めた CT 値の下限</param>
/// <param name="Upper">含めた CT 値の上限</param>
/// <param name="HitLimit">広がりすぎて途中で止めた（範囲を狭くした方がよい）</param>
public sealed record RegionResult(long VoxelCount, double VolumeMl, double MeanHu, double StandardDeviationHu, Vec3 SizeMm, int Lower, int Upper, bool HitLimit)
{
    /// <summary>同じ体積の球の直径（mm）。結節の大きさの目安</summary>
    public double EquivalentDiameterMm => Math.Cbrt(6 * VolumeMl * 1000 / Math.PI);
}

/// <summary>
/// 領域拡張（リージョングローイング）。シードのボクセルから始めて、CT 値が範囲の中にある隣（上下・前後・左右の 6 方向）へ
/// 次々に広げ、つながった塊を 1 つの領域として切り出す。結節・臓器・血管などの体積を測るのに使う。
/// </summary>
public static class RegionGrowing
{
    /// <summary>
    /// シード（患者座標 mm）の CT 値 ± tolerance の範囲で、つながった領域を求める。
    /// maxFraction はボリューム全体に対する上限の割合で、これを超えたら止めて HitLimit を立てる（体全体に漏れたとき）。
    /// シードがボリュームの外なら null。
    /// </summary>
    public static RegionResult? Grow(Volume volume, Vec3 seedPatient, int tolerance, double maxFraction = 0.25)
    {
        ArgumentNullException.ThrowIfNull(volume);
        var idx = volume.Geometry.PatientToIndex(seedPatient);
        int sx = (int)Math.Round(idx.X), sy = (int)Math.Round(idx.Y), sz = (int)Math.Round(idx.Z);
        if ((uint)sx >= (uint)volume.Width || (uint)sy >= (uint)volume.Height || (uint)sz >= (uint)volume.Depth) return null;
        int seedValue = volume[sx, sy, sz];
        tolerance = Math.Max(0, tolerance);
        return GrowRange(volume, sx, sy, sz, seedValue - tolerance, seedValue + tolerance, maxFraction);
    }

    /// <summary>シード（ボクセルの番号）から、CT 値が lower 以上 upper 以下でつながった領域を求める</summary>
    public static RegionResult GrowRange(Volume volume, int sx, int sy, int sz, int lower, int upper, double maxFraction = 0.25)
    {
        ArgumentNullException.ThrowIfNull(volume);
        int w = volume.Width, h = volume.Height, d = volume.Depth;
        if ((uint)sx >= (uint)w || (uint)sy >= (uint)h || (uint)sz >= (uint)d) throw new ArgumentOutOfRangeException(nameof(sx), "シードがボリュームの外です。");
        var data = volume.Data;
        long total = volume.VoxelCount, limit = Math.Max(1, (long)(total * Math.Clamp(maxFraction, 0, 1)));
        bool In(int i) => data[i] >= lower && data[i] <= upper;

        int seed = (sz * w * h) + (sy * w) + sx;
        var empty = new RegionResult(0, 0, 0, 0, new Vec3(0, 0, 0), lower, upper, false);
        if (!In(seed)) return empty;

        var visited = new BitArray(checked((int)total));
        var queue = new Queue<int>();
        visited[seed] = true;
        queue.Enqueue(seed);
        long count = 0;
        double sum = 0, sumSq = 0;
        int minX = sx, maxX = sx, minY = sy, maxY = sy, minZ = sz, maxZ = sz;
        bool hitLimit = false;
        int slice = w * h;
        while (queue.Count > 0)
        {
            int i = queue.Dequeue();
            count++;
            double v = data[i];
            sum += v;
            sumSq += v * v;
            int z = i / slice, rem = i - (z * slice), y = rem / w, x = rem - (y * w);
            if (x < minX) minX = x; else if (x > maxX) maxX = x;
            if (y < minY) minY = y; else if (y > maxY) maxY = y;
            if (z < minZ) minZ = z; else if (z > maxZ) maxZ = z;
            if (count >= limit) { hitLimit = true; break; }
            void Try(int j)
            {
                if (visited[j] || !In(j)) return;
                visited[j] = true;
                queue.Enqueue(j);
            }
            if (x > 0) Try(i - 1);
            if (x < w - 1) Try(i + 1);
            if (y > 0) Try(i - w);
            if (y < h - 1) Try(i + w);
            if (z > 0) Try(i - slice);
            if (z < d - 1) Try(i + slice);
        }
        double mean = sum / count;
        double sd = count > 1 ? Math.Sqrt(Math.Max(0, (sumSq - (count * mean * mean)) / (count - 1))) : 0;
        var g = volume.Geometry;
        var size = new Vec3((maxX - minX + 1) * g.SpacingX, (maxY - minY + 1) * g.SpacingY, (maxZ - minZ + 1) * g.SpacingZ);
        return new RegionResult(count, count * g.VoxelVolumeMm3 / 1000, mean, sd, size, lower, upper, hitLimit);
    }
}
