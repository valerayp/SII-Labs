using System.Numerics;

// Комплексное представление замкнутой внешней границы по методике ЛР 3.
sealed class Contour
{
    public const int N = 64;
    public Complex[] EV {get;} = new Complex[N];
    public Complex[] ACF {get;} = new Complex[N];
    public double Residual {get;}
    public PointF[] Samples {get;} = new PointF[N];
    public double Norm {get;}
    public Contour(Point[] chain)
    {
        var length = new double[chain.Length+1];
        for (int i=0;i<chain.Length;i++)
        {
            var a = chain[i]; var b = chain[(i+1)%chain.Length];
            length[i+1] = length[i] + Math.Sqrt(Math.Pow(b.X-a.X,2)+Math.Pow(b.Y-a.Y,2));
        }
        if (length[^1] <= 0) throw new ArgumentException("Нулевая длина контура.");
        int k = 0;
        var z = new Complex[N];
        for(int j=0;j<N;j++)
        {
            double s = length[^1]*j/N;
            while (k+1<chain.Length && length[k+1]<=s) k++;
            double t = (s-length[k]) / (length[k+1]-length[k]);
            var a = chain[k]; var b = chain[(k+1)%chain.Length];
            double x = a.X+t*(b.X-a.X), y = a.Y+t*(b.Y-a.Y);
            Samples[j] = new PointF((float)x,(float)y);
            z[j] = new Complex(x,-y); // Ось Y изображения направлена вниз.
        }
        Complex sum = Complex.Zero;
        for(int j=0;j<N;j++) { EV[j]=z[(j+1)%N]-z[j]; sum+=EV[j]; }
        Residual = sum.Magnitude;
        Norm = Math.Sqrt(EV.Sum(v => v.Real*v.Real+v.Imaginary*v.Imaginary));
        for(int m=0;m<N;m++) ACF[m]=Correlate(this,m);
    }
    public Complex Correlate(Contour other, int shift)
    {
        Complex z = Complex.Zero;
        for (int i=0;i<N;i++) z += EV[i]*Complex.Conjugate(other.EV[(i+shift)%N]);
        return z/Math.Max(1e-12,Norm*other.Norm);
    }
    public Complex BestICF(Contour other)
    {
        Complex best=Complex.Zero;
        for(int m=0;m<N;m++)
        {
            var c=Correlate(other,m);
            if(c.Magnitude>best.Magnitude) best=c;
        }
        return best;
    }
}
