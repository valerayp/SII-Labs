// ЛР 1. Каскады Хаара в Emgu CV.
sealed class Lab : IDisposable
{
    public const int Id = 1;
    readonly CascadeClassifier face = new("models/haarcascade_frontalface_default.xml");
    readonly CascadeClassifier eye = new("models/haarcascade_eye.xml");
    readonly LocalCamera camera = new();
    public object Run(string action, byte[] bytes, IQueryCollection q)
    {
        if (action == "stop") { camera.Dispose(); return new {ok=true}; }
        if (action == "capture") return new {image = camera.Capture()};
        using var gray = Frame.Gray(bytes);
        if (q["equalize"] != "0") CvInvoke.EqualizeHist(gray, gray);
        int size = Frame.Number(q,"size",48,24,240);
        int neighbors = Frame.Number(q,"neighbors",5,2,15);
        var faces = face.DetectMultiScale(gray, 1.1, neighbors, new Size(size, size), Size.Empty);
        var eyes = new List<int[]>();
        foreach (var r in faces)
        {
            // Для каждого лица оставляем по одному подходящему кандидату слева и справа.
            var roi = new Rectangle(r.X, r.Y + r.Height / 10, r.Width, r.Height * 53 / 100);
            using var top = new Mat(gray,roi);
            int min = Math.Max(10,r.Width/9), max = r.Width*44/100;
            var candidates = eye.DetectMultiScale(top,1.07,4,new Size(min,min),new Size(max,max));
            foreach(var group in candidates.Where(e => e.Y + e.Height/2 > roi.Height/5)
                         .GroupBy(e => e.X + e.Width/2 < r.Width/2))
            {
                var e = group.OrderByDescending(e => e.Width).First();
                e.Offset(roi.Location);
                eyes.Add(Frame.Box(e));
            }
        }
        return new {faces = faces.Select(Frame.Box).ToArray(), eyes};
    }
    public void Dispose() {camera.Dispose(); face.Dispose(); eye.Dispose();}
}
