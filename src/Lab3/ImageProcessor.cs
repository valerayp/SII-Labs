using System.Text;

static class ImageProcessor
{
    public static Rectangle Bounds(Point[] points)
    {
        int x=points.Min(p=>p.X), y=points.Min(p=>p.Y);
        return Rectangle.FromLTRB(x,y,points.Max(p=>p.X)+1,points.Max(p=>p.Y)+1);
    }
    public static object ProcessImage(Mat gray, Template[] library, int min, bool adaptive, bool invert)
    {
        byte[] grayscale=CvInvoke.Imencode(".png",gray);
        if(invert) CvInvoke.BitwiseNot(gray,gray);
        using var mask=new Mat();
        if(adaptive) CvInvoke.AdaptiveThreshold(gray,mask,255,AdaptiveThresholdType.GaussianC,ThresholdType.BinaryInv,51,9);
        else CvInvoke.Threshold(gray,mask,0,255,ThresholdType.Otsu|ThresholdType.BinaryInv);
        byte[] raw=CvInvoke.Imencode(".png",mask);
        // Открытие 2 × 2 удаляет одиночные пиксели. Компенсируем смещение чётного ядра.
        using var element=CvInvoke.GetStructuringElement(MorphShapes.Rectangle,new Size(2,2),new Point(0,0));
        CvInvoke.Erode(mask,mask,element,new Point(0,0),1,BorderType.Constant,new Emgu.CV.Structure.MCvScalar(0));
        CvInvoke.Dilate(mask,mask,element,new Point(1,1),1,BorderType.Constant,new Emgu.CV.Structure.MCvScalar(0));
        using var all=new VectorOfVectorOfPoint();
        CvInvoke.FindContours(mask,all,null,RetrType.External,ChainApproxMethod.ChainApproxNone);
        var parts=all.ToArrayOfArray().Where(p=>p.Length>=8)
            .Select(p=>(points:p, rect:Bounds(p))).ToList();
        var samples=parts
            .Where(x=>x.rect.Height>=min && x.rect.Width>=2 && x.rect.Width<gray.Width*.65 &&
                      x.rect.Height<gray.Height*.94 && x.rect.Width<x.rect.Height*2.3)
            .OrderBy(x=>x.rect.Top+x.rect.Height/2).Take(800).ToList();
        int accepted=samples.Count, count=0;
        bool russian=library.Any(t=>t.Letter=='Ы');
        var accents=parts.Where(p=>p.rect.Height<min).ToArray();
        var boxes=new List<object>();
        double maxError=0, scoreSum=0;
        var output=new StringBuilder();
        while(samples.Count>0)
        {
            var first=samples[0].rect;
            int center=first.Top+first.Height/2;
            var row=samples.Where(x=>x.rect.Top<=center && x.rect.Bottom>=center)
                          .OrderBy(x=>x.rect.Left).ToList();
            if (output.Length>0) output.AppendLine();
            int right=-1;
            for (int j=0;j<row.Count;j++)
            {
                var item=row[j];
                samples.Remove(item);
                var r=item.rect;
                // Соединяем основание с надстрочным знаком. Для Ы учитываем соседнюю
                // узкую стойку. Вектор строится по главной части, растр — по всей букве.
                if (russian)
                {
                    foreach(var mark in accents)
                    {
                        var m=mark.rect;
                        if(m.Left>=r.Left-1 && m.Right<=r.Right+1 && m.Bottom<=r.Top &&
                           r.Top-m.Bottom<=r.Height*.19 && m.Height<=r.Height*.32)
                            r=Rectangle.Union(r,m);
                    }
                    if(j+1<row.Count)
                    {
                        var next=row[j+1];
                        var n=next.rect;
                        if(n.Width<r.Height*.27 && n.Height>r.Height*.88 &&
                           Math.Abs(n.Bottom-r.Bottom)<r.Height*.15 && n.Left-r.Right<=r.Height*.2)
                        {
                            var united=Rectangle.Union(r,n);
                            var test=TemplateFinder.Find(Template.From('?',mask,united,item.points),library);
                            if (test.Letter=='Ы' && test.Score>.79)
                            { r=united; j++; samples.Remove(next); }
                        }
                    }
                }
                count++;
                var symbol=Template.From('?',mask,r,item.points);
                var found=TemplateFinder.Find(symbol,library);
                maxError=Math.Max(maxError,symbol.Shape.Residual);
                scoreSum+=found.Score;
                if(right>=0 && r.Left-right>r.Height*.28) output.Append(' ');
                output.Append(found.Score>=.65?found.Letter:'?');
                right=r.Right;
                boxes.Add(new {rect=Frame.Box(r), letter=found.Letter.ToString(),
                    score=Math.Round(found.Score,4),icf=Math.Round(found.Icf,4),
                    points=symbol.Shape.Samples.Select(p=>new[]{Math.Round(p.X,1),Math.Round(p.Y,1)}).ToArray()});
            }
        }
        CvInvoke.BitwiseNot(mask,mask);
        return new {grayscale,raw,total=all.Size, accepted, count, boxes, limit=accepted==800, maxError,
            mean=count==0?0:scoreSum/count, text=output.ToString(), binary=CvInvoke.Imencode(".png",mask)};
    }
}

sealed class Lab : IDisposable
{
    public const int Id=3;
    Template[] library=Array.Empty<Template>();
    public object Run(string action,byte[] bytes,IQueryCollection q)
    {
        if (action=="log")
        {
            if(bytes.Length<=60000)
                Console.WriteLine("\nTesseract OCR\n"+Encoding.UTF8.GetString(bytes).Replace("\u001b",""));
            return new {ok=true};
        }
        using var gray=Frame.Gray(bytes);
        if(action=="templates")
        {
            var abc=q["abc"].ToString();
            if(abc.Length is < 1 or > 100) throw new ArgumentException("Проверьте алфавит.");
            library=TemplateGenerator.Make(gray,abc);
            return new {count=library.Length};
        }
        if(library.Length==0) throw new ArgumentException("Не загружены шаблоны.");
        return ImageProcessor.ProcessImage(gray,library,Frame.Number(q,"min",15,4,140),
            q["mode"]=="adaptive", q["invert"]=="1");
    }
    public void Dispose() {}
}
