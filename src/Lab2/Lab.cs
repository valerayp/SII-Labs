using Emgu.CV.Features2D;

// ЛР 2. Эталон хранится между вызовами, при смене изображения пересчитывается.
sealed class Lab : IDisposable
{
    public const int Id = 2;
    readonly LocalCamera camera = new();
    readonly SIFT sift = new(1350);
    readonly BFMatcher matcher = new(DistanceType.L2, false);
    readonly Mat descriptors = new();
    PointF[] keypoints = Array.Empty<PointF>();
    Size referenceSize;
    public object Run(string action, byte[] bytes, IQueryCollection q)
    {
        if (action == "stop") { camera.Dispose(); return new {ok=true}; }
        if (action == "capture") return new {image = camera.Capture()};
        using var image = Frame.Gray(bytes);
        using var points = new VectorOfKeyPoint();
        if (action == "reference")
        {
            sift.DetectAndCompute(image, null, points, descriptors, false);
            keypoints = points.ToArray().Select(p => p.Point).ToArray();
            referenceSize = image.Size;
            if (keypoints.Length < 8) throw new ArgumentException("На образце мало особенностей. Выберите более детальный объект.");
            return new {count = keypoints.Length};
        }
        if (keypoints.Length < 8) throw new ArgumentException("Сначала выберите образец.");
        double ratio = Frame.Number(q, "ratio", 75, 45, 95) / 100.0;
        int threshold = Frame.Number(q, "min", 10, 6, 60);
        using var scene = new Mat();
        sift.DetectAndCompute(image, null, points, scene, false);
        var kp = points.ToArray();
        int good = 0, inliers = 0;
        var lines = new List<float[]>();
        float[][] outline = Array.Empty<float[]>();
        object Result() => new { reference = keypoints.Length, scene = kp.Length, good, inliers, lines, outline };
        if (kp.Length < 2 || scene.IsEmpty) return Result();
        using var matches = new VectorOfVectorOfDMatch();
        matcher.KnnMatch(descriptors, scene, matches, 2, null, false);
        var pairs = matches.ToArrayOfArray()
            .Where(m => m.Length == 2 && m[0].Distance < ratio * m[1].Distance)
            .Select(m => m[0]).OrderBy(m => m.Distance).DistinctBy(m => m.TrainIdx).ToArray();
        good = pairs.Length;
        if (good < 4) return Result();
        var a = pairs.Select(m => keypoints[m.QueryIdx]).ToArray();
        var b = pairs.Select(m => kp[m.TrainIdx].Point).ToArray();
        using var mask = new Mat();
        using var h = CvInvoke.FindHomography(a,b,RobustEstimationAlgorithm.Ransac,3.0,mask);
        if (h.IsEmpty || mask.IsEmpty) return Result();
        var flags = mask.GetData().Cast<byte>().ToArray();
        for (int i = 0; i < flags.Length; i++)
        {
            if (flags[i] == 0) continue;
            inliers++;
            if (lines.Count < 36) lines.Add(new[] { a[i].X, a[i].Y, b[i].X, b[i].Y });
        }
        if (inliers < threshold || inliers < good * 0.40) return Result();
        int w = referenceSize.Width-1, t = referenceSize.Height-1;
        var corners = CvInvoke.PerspectiveTransform(new PointF[] {new(0,0),new(w,0),new(w,t),new(0,t)},h);
        if (Plausible(corners,image.Size)) outline = corners.Select(p=>new[]{p.X,p.Y}).ToArray();
        return Result();
    }
    // Последовательные повороты сторон должны сохранять знак. Отсекаем вырожденные проекции.
    static bool Plausible(PointF[] p, Size s)
    {
        double twiceArea = 0;
        for(int i=0;i<4;i++)
        {
            var a=p[i]; var b=p[(i+1)%4]; var c=p[(i+2)%4];
            if (!float.IsFinite(a.X+a.Y) || a.X < -s.Width*.35 || a.X > s.Width*1.35 ||
                a.Y < -s.Height*.35 || a.Y > s.Height*1.35) return false;
            if ((b.X-a.X)*(c.Y-b.Y) - (b.Y-a.Y)*(c.X-b.X) <= 0) return false;
            twiceArea += a.X*b.Y-a.Y*b.X;
        }
        return twiceArea > 800 && twiceArea < 2.6*s.Width*s.Height;
    }
    public void Dispose() {camera.Dispose(); descriptors.Dispose(); sift.Dispose(); matcher.Dispose();}
}
