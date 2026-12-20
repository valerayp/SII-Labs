using System.Numerics;

sealed record Template(char Letter, Contour Shape, double Aspect, byte[] Pixels)
{
    public static Template From(char letter, Mat mask, Rectangle r, Point[] points)
    {
        using var roi=new Mat(mask,r);
        using var sample=new Mat();
        CvInvoke.Resize(roi,sample,new Size(24,32),0,0,Inter.Area);
        return new(letter,new Contour(points),(double)r.Width/r.Height,sample.GetData().Cast<byte>().ToArray());
    }
}

static class TemplateGenerator
{
    // Браузер рисует каждый символ выбранного алфавита в своей клетке 80 × 90.
    public static Template[] Make(Mat atlas,string alphabet)
    {
        if (atlas.Width!=80*10 || atlas.Height!=90*((alphabet.Length+9)/10))
            throw new ArgumentException("Размер листа шаблонов не совпал с алфавитом.");
        var result=new List<Template>();
        CvInvoke.Threshold(atlas,atlas,150,255,ThresholdType.BinaryInv);
        for(int i=0;i<alphabet.Length;i++)
        {
            using var cell=new Mat(atlas,new Rectangle(i%10*80,i/10*90,80,90));
            using var contours=new VectorOfVectorOfPoint();
            CvInvoke.FindContours(cell,contours,null,RetrType.External,ChainApproxMethod.ChainApproxNone);
            var parts=contours.ToArrayOfArray();
            var best=parts.OrderByDescending(c=>c.Length).FirstOrDefault();
            if(best is {Length: > 6}) result.Add(Template.From(alphabet[i],cell,ImageProcessor.Bounds(parts.SelectMany(p=>p).ToArray()),best));
        }
        return result.ToArray();
    }
}

sealed record FoundTemplateDesc(char Letter, double Score, double Icf, double Angle, double Scale);

static class TemplateFinder
{
    static double Diff(Template a,Template b)
    {
        double d=0;
        for(int i=1;i<=32;i++) d+=Complex.Abs(a.Shape.ACF[i]-b.Shape.ACF[i]);
        return d/32 + .15*Math.Abs(Math.Log(a.Aspect/b.Aspect));
    }
    public static FoundTemplateDesc Find(Template sample,Template[] library)
    {
        FoundTemplateDesc best=new('?',0,0,0,0);
        foreach(var candidate in library.OrderBy(t=>Diff(sample,t)).Take(8))
        {
            var icf=sample.Shape.BestICF(candidate.Shape);
            int distance=0;
            for(int i=0;i<sample.Pixels.Length;i++)
                distance+=Math.Abs(sample.Pixels[i]-candidate.Pixels[i]);
            // Отверстия символов влияют на растровую часть, но не на внешний контур.
            double raster=1.0-distance/(255.0*sample.Pixels.Length);
            double score=.55*icf.Magnitude+.45*raster;
            if(score>best.Score) best=new(candidate.Letter,score,icf.Magnitude,
                icf.Phase*180/Math.PI,sample.Shape.Norm/candidate.Shape.Norm);
        }
        return best;
    }
}
