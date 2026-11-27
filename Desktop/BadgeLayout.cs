using System.Text.Json;
using System.Text.RegularExpressions;
using Tesseract;

namespace RegistroVoti;

internal static class BadgeLayout
{
    private sealed class Band(int left,int right,int y)
    {
        internal int Left=left, Right=right, Top=y, Bottom=y;
        internal bool Similar(Band other,int width)=>Math.Abs(Left-other.Left)<width*.018 && Math.Abs(Right-other.Right)<width*.027;
    }
    private sealed record Glyph(string raw,double ratio,string bits);
    private static readonly Lazy<Glyph[]> Templates=new(()=>JsonSerializer.Deserialize<Glyph[]>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"grade_glyphs.json")))??[]);
    private static readonly Regex DatePattern=new(@"\b(\d{1,2})\s*[./-]\s*(\d{1,2})\s*[./-]\s*(\d{4}|\d{2})\b");

    internal static List<Draft> Read(TesseractEngine engine,Pix image,int[] pixels,int width,int height)
    {
        var bands=Detect(pixels,width,height);
        var rows=new List<Draft>();
        foreach(var band in bands)
        {
            int span=band.Right-band.Left;
            int sampleX=Math.Max(0,band.Left-Math.Max(4,(int)Math.Round(span*.13)));
            int top=(band.Top+band.Bottom)/2, bottom=top;
            int background=pixels[top*width+sampleX];
            while(top>0 && Same(pixels[(top-1)*width+sampleX],background)) top--;
            while(bottom+1<height && Same(pixels[(bottom+1)*width+sampleX],background)) bottom++;
            bool mobile=span>width*.09;
            int x=band.Right+(int)Math.Round(span*(mobile?.08:1.5)), end=(int)(width*(mobile?.89:.49));
            if(x>=end || bottom-top>height/3) continue;
            string details=Text(engine,image,new Rect(x,top,end-x,bottom-top+1),PageSegMode.SingleBlock);
            var date=DatePattern.Match(details);
            var before=(date.Success?details[..date.Index]:details).Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
            string kind=Core.Types.FirstOrDefault(t=>details.Contains(t,StringComparison.OrdinalIgnoreCase))??"Scritto";
            var names=before.Select(line=>Regex.Replace(line,@"\b(Scritto|Orale|Pratico|Laboratorio)\b","",RegexOptions.IgnoreCase).Trim())
                .Where(line=>line.Any(char.IsLetter));
            string name=string.Join(" ",names);
            if(string.IsNullOrWhiteSpace(name)) continue;
            var raw=Match(pixels,width,band)??Text(engine,image,new Rect(band.Left,band.Top,span+1,band.Bottom-band.Top+1),PageSegMode.SingleWord);
            string day="";
            if(date.Success)
            {
                int year=int.Parse(date.Groups[3].Value);
                if(year<100) year+=2000;
                string iso=$"{year:0000}-{int.Parse(date.Groups[2].Value):00}-{int.Parse(date.Groups[1].Value):00}";
                if(DateOnly.TryParseExact(iso,"yyyy-MM-dd",out _)) day=iso;
            }
            var draft=new Draft(name,raw,day,kind);
            if(Core.Parse(draft with {date="2000-01-01"})!=null) rows.Add(draft);
        }
        return rows;
    }

    private static string Text(TesseractEngine engine,Pix image,Rect region,PageSegMode mode)
    {
        using var page=engine.Process(image,region,mode);
        return page.GetText().Trim();
    }

    private static List<Band> Detect(int[] pixels,int width,int height)
    {
        var candidates=new List<Band>();
        Band? band=null;
        int end=(int)(width*(width>height*1.4?.08:.26));
        for(int y=0;y<=height;y++)
        {
            int left=end,right=0,count=0;
            if(y<height)
            {
                int first=-1,last=-1,hits=0;
                int allowedGap=Math.Max(3,(int)(width*.016));
                for(int x=0;x<end;x++)
                {
                    int pixel=pixels[y*width+x], r=(pixel>>16)&255, g=(pixel>>8)&255, b=pixel&255;
                    int max=Math.Max(r,Math.Max(g,b));
                    if(max<=60 || max-Math.Min(r,Math.Min(g,b))<=45) continue;
                    if(first<0 || x-last>allowedGap)
                    {
                        first=x;
                        hits=0;
                    }
                    last=x;
                    hits++;
                    if(hits<=count) continue;
                    left=first;
                    right=last;
                    count=hits;
                }
            }
            int span=right-left+1;
            if(span>=Math.Max(12,width*.021) && span<width*.23 && count>span*.52)
            {
                band??=new Band(left,right,y);
                band.Left=Math.Min(band.Left,left);
                band.Right=Math.Max(band.Right,right);
                band.Bottom=y;
            }
            else if(band!=null)
            {
                int h=band.Bottom-band.Top+1;
                double ratio=(band.Right-band.Left+1)/(double)h;
                if(h>=8 && ratio is >1.25 and <4.5) candidates.Add(band);
                band=null;
            }
        }
        var best=candidates.MaxBy(candidate=>candidates.Count(other=>candidate.Similar(other,width)));
        return best==null?[]:candidates.Where(candidate=>candidate.Similar(best,width)).ToList();
    }

    private static bool Same(int a,int b)
    {
        for(int shift=0;shift<=16;shift+=8)
            if(Math.Abs(((a>>shift)&255)-((b>>shift)&255))>=8) return false;
        return true;
    }
    private static bool Ink(int pixel)=>(pixel&255)>150 && ((pixel>>8)&255)>150 && ((pixel>>16)&255)>150;

    private static string? Match(int[] pixels,int width,Band band)
    {
        int l=band.Right+1,r=band.Left,t=band.Bottom+1,b=band.Top;
        for(int y=band.Top;y<=band.Bottom;y++)
            for(int x=band.Left;x<=band.Right;x++)
                if(Ink(pixels[y*width+x])) {l=Math.Min(l,x);r=Math.Max(r,x);t=Math.Min(t,y);b=Math.Max(b,y);}
        if(l>r || t>b) return null;
        int w=r-l+1,h=b-t+1;
        char[] mask=new char[384];
        for(int i=0;i<mask.Length;i++)
        {
            int x=l+(int)((i%24+.5)*w/24), y=t+(int)((i/24+.5)*h/16);
            mask[i]=Ink(pixels[y*width+x])?'1':'0';
        }
        var scores=new Dictionary<string,double>();
        foreach(var glyph in Templates.Value)
        {
            if(glyph.bits.Length!=mask.Length) continue;
            int differences=0;
            for(int i=0;i<mask.Length;i++) if(mask[i]!=glyph.bits[i]) differences++;
            double score=differences/384.0+Math.Abs(Math.Log(w/(double)h/glyph.ratio))*.28;
            scores[glyph.raw]=Math.Min(scores.GetValueOrDefault(glyph.raw,1),score);
        }
        var ranked=scores.OrderBy(pair=>pair.Value).Take(2).ToArray();
        return ranked.Length==2 && ranked[0].Value<.12 && ranked[1].Value-ranked[0].Value>.045?ranked[0].Key:null;
    }
}
