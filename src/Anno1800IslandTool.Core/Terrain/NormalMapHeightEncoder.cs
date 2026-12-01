using System.Runtime.Intrinsics;
using System.Buffers;
namespace Anno1800IslandTool.Core.Terrain;

/// <summary>Samples the fixed page lattice at texel centres, including its gutter.
/// Page bounds must not be rounded to the gameplay grid or shortened at the island edge.</summary>
public static class NormalMapHeightEncoder
{
    public static double TexelCoordinate(int pageIndex, int lod, int size, int texel, int fullSize = 528)
    {
        var span = 512d * (1 << Math.Clamp(lod, 0, 20));
        return pageIndex * span + ((texel + .5) / Math.Max(1, size) * 66d / 64d - 1d / 64d - .5 / Math.Max(1, fullSize) * 66d / 64d) * span;
    }

    public static NormalMapPage Encode(NormalMapPage source, Func<double, double, float> sampleWorldHeight, Func<double,double,double,float>? filteredSample = null)
        => Encode(source, sampleWorldHeight, filteredSample, null);

    public delegate void SampleLattice(double[] xs, double[] zs, int width, int height, double spacing, double[] values);

    public static NormalMapPage Encode(NormalMapPage source, Func<double, double, float> sampleWorldHeight, Func<double,double,double,float>? filteredSample, SampleLattice? sampleLattice)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(sampleWorldHeight);
        var scratch = new List<double[]>();
        double[] Rent(int count)
        {
            var buffer = ArrayPool<double>.Shared.Rent(count);
            scratch.Add(buffer);
            return buffer;
        }
        try
        {
        var result = new NormalMapPage
        {
            Key = source.Key, OriginalRelativePath = source.OriginalRelativePath,
            DownsampledWidth = source.DownsampledWidth, DownsampledHeight = source.DownsampledHeight,
            RawUnknownFields = source.RawUnknownFields,
            DeltaLevels = source.DeltaLevels.Select(l => new QuantizedDeltaLevel
            { Width = l.Width, Height = l.Height, ScaleFactor = l.ScaleFactor, QuantBits = l.QuantBits }).ToList()
        };
        // csFinalHeightMapCompaction maps full-resolution pixel i to
        // (i-border)/(fullSize-2*border), without a half-pixel offset.
        var fullWidth = Math.Max(source.DownsampledWidth, source.DeltaLevels.Select(l => l.Width).DefaultIfEmpty(0).Max());
        var fullHeight = Math.Max(source.DownsampledHeight, source.DeltaLevels.Select(l => l.Height).DefaultIfEmpty(0).Max());
        double[] Sample(int width, int height)
        {
            var values = Rent(checked(width * height));
            var xs = Rent(Math.Max(0, width));
            for (var x = 0; x < width; x++) xs[x] = TexelCoordinate(source.Key.X, source.Key.Lod, width, x, fullWidth);
            double spacing = 512d * (1 << Math.Clamp(source.Key.Lod, 0, 20)) * 66 / 64 / Math.Min(width, height);
            if (sampleLattice != null)
            {
                var zs = Rent(height);
                for (int y = 0; y < height; y++) zs[y] = TexelCoordinate(source.Key.Y, source.Key.Lod, height, y, fullHeight);
                sampleLattice(xs, zs, width, height, spacing, values);
            }
            else
            {
                for (var y = 0; y < height; y++)
                {
                    var z = TexelCoordinate(source.Key.Y, source.Key.Lod, height, y, fullHeight);
                    for (var x = 0; x < width; x++)
                        values[y * width + x] = TerrainHeightEncoding.WorldHeightToNormalPageRaw(filteredSample is null?sampleWorldHeight(xs[x], z):filteredSample(xs[x],z,spacing));
                }
            }
            return values;
        }
        var parent = Sample(source.DownsampledWidth, source.DownsampledHeight);
        result.DownsampledSamples = new int[checked(source.DownsampledWidth * source.DownsampledHeight)];
        for (int i = 0; i < result.DownsampledSamples.Length; i++) result.DownsampledSamples[i] = (int)parent[i];
        var parentWidth = source.DownsampledWidth;
        var parentHeight = source.DownsampledHeight;
        // Files store finest first. Reconstruction runs in the opposite direction.
        var levels = result.DeltaLevels.Where(l => l.Width > 0 && l.Height > 0)
            .OrderBy(l => l.Width * (long)l.Height).ToArray();
        for (int levelIndex = 0; levelIndex < levels.Length; levelIndex++)
        {
            var level = levels[levelIndex];
            var desired = Sample(level.Width, level.Height);
            var length = checked(level.Width * level.Height);
            bool doubled = level.Width == 2 * parentWidth && level.Height == 2 * parentHeight;
            if (doubled && parent[0] == desired[0] && parent[0] is >= 0 and <= 65535 &&
                parent[0] == Math.Truncate(parent[0]) &&
                parent.AsSpan(0, parentWidth * parentHeight).IndexOfAnyExcept(parent[0]) < 0 &&
                desired.AsSpan(0, length).IndexOfAnyExcept(parent[0]) < 0)
            {
                // Identical integer lattices have zero residual everywhere, including the gutter.
                level.ScaleFactor = Math.Max(1, Math.Abs(level.ScaleFactor ?? 1));
                level.QuantizedSamples = new int[length];
                Array.Fill(level.QuantizedSamples, 1 << (Math.Clamp(level.QuantBits ?? 8, 1, 16) - 1));
                parent = desired; parentWidth = level.Width; parentHeight = level.Height;
                continue;
            }
            var predicted = Rent(length);
            // The parent lattice is identical for every row/column: calculate its
            // mirror addresses and Hermite weights once rather than per texel.
            var xTaps = BuildTaps(parentWidth, level.Width);
            var yTaps = BuildTaps(parentHeight, level.Height);
            var half = 1 << (Math.Clamp(level.QuantBits ?? 8, 1, 16) - 1);
            // For a 2x refinement the four possible fractional positions have
            // exactly representable binary weights. Mirroring changes only addresses.
            var kernels = new double[4, 16];
            if (doubled)
                for (int py = 0; py < 2; py++)
                for (int px = 0; px < 2; px++)
                for (int j = 0; j < 4; j++)
                for (int k = 0; k < 4; k++)
                    kernels[2 * py + px, 4 * j + k] = yTaps[4 * py + j].Weight * xTaps[4 * px + k].Weight;
            int interiorEnd = doubled && Vector256.IsHardwareAccelerated && level.Width >= 16
                ? 4 + (level.Width - 8) / 8 * 8 : 0;
            if (interiorEnd > 4)
                PredictInterior(parent, parentWidth, predicted, level.Width, level.Height, interiorEnd, yTaps, kernels);
            double positive = 0, negative = 0;
            for (var y = 0; y < level.Height; y++)
            for (var x = 0; x < level.Width; x++)
            {
                var i = y * level.Width + x;
                double value = 0, weightSum = 0;
                if (x >= 4 && x < interiorEnd)
                {
                    value = predicted[i];
                    weightSum = 1;
                }
                else if (doubled)
                {
                    int kernel = 2 * (y & 1) + (x & 1);
                    for (int j = 0; j < 4; j++)
                    {
                        int row = yTaps[y * 4 + j].Index * parentWidth;
                        for (int k = 0; k < 4; k++)
                            value += parent[row + xTaps[x * 4 + k].Index] * kernels[kernel, 4 * j + k];
                    }
                    weightSum = 1;
                }
                else
                for (int ty = 0; ty < 4; ty++)
                for (int tx = 0; tx < 4; tx++)
                {
                    var xt = xTaps[x * 4 + tx];
                    var yt = yTaps[y * 4 + ty];
                    var weight = xt.Weight * yt.Weight;
                    value += parent[yt.Index * parentWidth + xt.Index] * weight;
                    weightSum += weight;
                }
                predicted[i] = weightSum > 0 ? value / weightSum : 0;
                var residual = desired[i] - predicted[i];
                positive = Math.Max(positive, residual);
                negative = Math.Max(negative, -residual);
            }
            var scale = Math.Max(1, Math.Abs(level.ScaleFactor ?? 1));
            // Widen the quantization range when a sharp edit cannot fit the vanilla range.
            while (scale > 1 && (positive * scale * half / 65535d > half - 1 || negative * scale * half / 65535d > half))
                scale = Math.Max(1, scale / 2);
            level.ScaleFactor = scale;
            level.QuantizedSamples = new int[length];
            for (var i = 0; i < length; i++)
            {
                var q = Math.Clamp((int)Math.Round((desired[i] - predicted[i]) * scale * half / 65535d, MidpointRounding.AwayFromZero), -half, half - 1);
                level.QuantizedSamples[i] = half + q;
                if (levelIndex + 1 < levels.Length)
                    predicted[i] += q * 65535d / (scale * (double)half);
            }
            parent = predicted; parentWidth = level.Width; parentHeight = level.Height;
        }
        return result;
        }
        finally
        {
            // Only scratch arrays are pooled; exported samples always own their arrays.
            foreach (var buffer in scratch) ArrayPool<double>.Shared.Return(buffer);
        }
    }

    // Four adjacent parent positions per lane group, keeping the sixteen scalar
    // multiply/add operations in order. Mirrored border texels use the scalar path.
    private static void PredictInterior(double[] parent, int stride, double[] output,
        int width, int height, int end, (int Index, double Weight)[] yTaps, double[,] kernels)
    {
        for (int y = 0; y < height; y++)
        {
            int parity = 2 * (y & 1);
            for (int x = 4; x < end; x += 8)
            {
                var even = Vector256<double>.Zero;
                var odd = Vector256<double>.Zero;
                for (int j = 0; j < 4; j++)
                {
                    int start = yTaps[4 * y + j].Index * stride + x / 2 - 2;
                    for (int k = 0; k < 4; k++)
                    {
                        int tap = 4 * j + k;
                        even += Vector256.LoadUnsafe(ref parent[start + k]) * kernels[parity, tap];
                        odd += Vector256.LoadUnsafe(ref parent[start + k + 1]) * kernels[parity + 1, tap];
                    }
                }
                int index = y * width + x;
                for (int lane = 0; lane < 4; lane++)
                {
                    output[index++] = even.GetElement(lane);
                    output[index++] = odd.GetElement(lane);
                }
            }
        }
    }

    public static double SampleParent(double[] values, int width, int height, double x, double y)
    {
        if (width <= 0 || height <= 0 || values.Length == 0) return 32768;
        // terrain_compress.fx: csSynthesize uses a=-0.5 cubic Hermite,
        // with mirror-once addressing (not clamp or bilinear interpolation).
        var x0 = (int)Math.Floor(x); var y0 = (int)Math.Floor(y);
        double result = 0, weightSum = 0;
        for (var j = y0 - 1; j <= y0 + 2; j++)
        {
            var wy = HermiteWeight(Math.Abs(j - y));
            var row = Mirror(j, height) * width;
            for (var i = x0 - 1; i <= x0 + 2; i++)
            {
                var weight = HermiteWeight(Math.Abs(i - x)) * wy;
                result += values[row + Mirror(i, width)] * weight;
                weightSum += weight;
            }
        }
        return weightSum > 0 ? result / weightSum : 0;
    }

    private static (int Index, double Weight)[] BuildTaps(int sourceSize, int targetSize)
    {
        var taps = new (int, double)[targetSize * 4];
        for (int p = 0; p < targetSize; p++)
        {
            var coordinate = (p + .5) * sourceSize / targetSize - .5;
            int first = (int)Math.Floor(coordinate) - 1;
            for (int i = 0; i < 4; i++)
                taps[p * 4 + i] = (Mirror(first + i, sourceSize), HermiteWeight(Math.Abs(first + i - coordinate)));
        }
        return taps;
    }

    private static int Mirror(int value, int size)
    {
        value = Math.Abs(value);
        if (value >= size) value = 2 * (size - 1) - value;
        return Math.Clamp(value, 0, size - 1);
    }

    private static double HermiteWeight(double x)
        => x <= 1 ? 1.5 * x * x * x - 2.5 * x * x + 1
            : x < 2 ? -.5 * x * x * x + 2.5 * x * x - 4 * x + 2 : 0;
}
