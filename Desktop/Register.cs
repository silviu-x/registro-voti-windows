using System.Runtime.InteropServices;
using System.Text.Json;
using System.Globalization;

namespace RegistroVoti;
internal record Draft(string subject, string label, string date, string kind);
internal record Grade(string id,string subject,double value,string label,string date,string type,string note,long ts,bool demo=false);
internal record Settings(string cutoff,string mode);
internal record Book(int v,long savedAt,bool demo,List<string> subjects,List<Grade> grades,Settings settings)
{
    internal static Book Empty() => new(1,0,false,["Italiano","Storia","Inglese","Matematica","Informatica","Sistemi e reti","TPSIT","Telecomunicazioni","Scienze motorie"],[],new($"{DateTime.Today.Year+(DateTime.Today.Month>=9?1:0)}-01-31","subjects"));
}
internal static class Core
{
    [DllImport("registro_core",CallingConvention=CallingConvention.Cdecl)]
    private static extern double rv_grade([MarshalAs(UnmanagedType.LPUTF8Str)]string raw);
    [DllImport("registro_core",CallingConvention=CallingConvention.Cdecl)]
    private static extern IntPtr rv_rows([MarshalAs(UnmanagedType.LPUTF8Str)]string text);
    [DllImport("registro_core",CallingConvention=CallingConvention.Cdecl)]
    private static extern void rv_free(IntPtr pointer);
    [DllImport("registro_core",CallingConvention=CallingConvention.Cdecl)]
    private static extern double rv_average(double[] sums,uint[] counts,nuint length,[MarshalAs(UnmanagedType.I1)]bool bySubject);
    internal static double Average(Book book)
    {
        var groups=book.grades.GroupBy(g=>g.subject).ToList();
        return rv_average(groups.Select(g=>g.Sum(v=>v.value)).ToArray(),groups.Select(g=>(uint)g.Count()).ToArray(),
            (nuint)groups.Count,book.settings.mode=="subjects");
    }
    internal static List<Draft> Rows(string text)
    {
        var pointer=rv_rows(text);
        try {return JsonSerializer.Deserialize<List<Draft>>(Marshal.PtrToStringUTF8(pointer)!)!;}
        finally {rv_free(pointer);}
    }
    internal static Grade? Parse(Draft row)
    {
        double value=rv_grade(row.label);
        string name=row.subject.Trim();
        if(name.Length is 0 or >40 || !double.IsFinite(value) ||
           !DateOnly.TryParseExact(row.date,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _) ||
           !Types.Contains(row.kind)) return null;
        return new(Guid.NewGuid().ToString("N"),name,value,row.label.Trim(),row.date,row.kind,"",DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }
    internal static readonly string[] Types=["Scritto","Orale","Pratico","Laboratorio"];
    private static string SubjectKey(string name)
    {
        string folded=System.Text.RegularExpressions.Regex.Replace(name.Normalize(System.Text.NormalizationForm.FormD)
            .ToLowerInvariant(),@"\p{M}","");
        string key=System.Text.RegularExpressions.Regex.Replace(folded,"[^a-z0-9]+"," ").Trim();
        return key.Replace(" ","") switch {
            "italiano" or "linguaeletteraturaitaliana" or "letteraturaitaliana" or "linguaitaliana"=>"italiano",
            "scienzemotorie" or "scienzemotorieesportive" or "educazionefisica" or "motoria"=>"scienze motorie",
            "inglese" or "linguainglese" or "linguastranierainglese" or "linguaeculturainglese"=>"inglese",
            "tpsit" or "tecnologieeprogettazionedisistemiinformaticieditelecomunicazioni" or
                "tecnologieeprogettazionedisistemiinformaticietelecomunicazioni"=>"tpsit",
            "educazionecivica" or "edcivica"=>"educazione civica",
            _=>key
        };
    }
    internal static bool SameSubject(string left,string right)=>SubjectKey(left)==SubjectKey(right);
    internal static bool Same(Grade a,Grade b) => a.value==b.value && a.date==b.date &&
        a.type==b.type && SameSubject(a.subject,b.subject);
}
internal sealed class Register
{
    private readonly string path;
    internal Book Book {get; private set;}
    internal Register(string directory)
    {
        path=Path.Combine(directory,"registro.json");
        Book=File.Exists(path)?Read(File.ReadAllText(path)):Book.Empty();
        if(Book.v!=1 || Book.grades==null || Book.subjects==null || Book.settings==null) throw new InvalidDataException();
    }
    internal int Add(IEnumerable<Grade> additions)
    {
        var (next,count)=AddTo(Book, additions);
        if(count>0) Save(next);
        return count;
    }
    internal static (Book Book, int Count) AddTo(Book book,IEnumerable<Grade> additions)
    {
        List<Grade> grades=book.grades.Where(g=>!book.demo || !g.demo).ToList();
        int original=grades.Count;
        List<string> subjects=[..book.subjects];
        foreach(var g in additions)
        {
            if(grades.Any(old=>Core.Same(old,g))) continue;
            var canonical=subjects.Find(s=>Core.SameSubject(s,g.subject));
            if(canonical==null) subjects.Add(g.subject);
            grades.Add(g with {subject=canonical??g.subject});
        }
        int count=grades.Count-original;
        return count==0 ? (book,0) : (book with {grades=grades,subjects=subjects,demo=false}, count);
    }
    internal static Book SaveGrade(Book book,Grade? previous,Grade entry)
    {
        var names=book.subjects.ToList();
        var canonical=names.Find(name=>Core.SameSubject(name,entry.subject));
        if(canonical==null) names.Add(entry.subject);
        else entry=entry with { subject=canonical };
        var existing=book.grades.Find(grade=>grade.id==entry.id);
        if(existing==entry) return book;
        if(previous!=null && previous!=existing)
            throw new InvalidOperationException("Il voto è cambiato. Riaprilo.");
        var entries=book.grades.Where(grade=>grade.id!=entry.id && !(book.demo && grade.demo)).ToList();
        entries.Add(entry);
        return book with { grades=entries,subjects=names,demo=false };
    }

    internal static Book Read(string json)
    {
        var book=JsonSerializer.Deserialize<Book>(json)??throw new InvalidDataException("Backup vuoto.");
        Validate(book);
        return book;
    }
    internal static Book ReadBackup(string json)
    {
        var book=Read(json);
        if(book.grades.Select(g=>g.id).Distinct().Count()!=book.grades.Count)
            throw new InvalidDataException("Il backup contiene identificativi di voto ripetuti.");
        return book;
    }

    internal static void Validate(Book book)
    {
        if(book.v!=1 || book.grades==null || book.subjects==null || book.settings==null ||
           !DateOnly.TryParseExact(book.settings.cutoff,"yyyy-MM-dd",out _) || book.settings.mode is not ("all" or "subjects"))
            throw new InvalidDataException("Formato del registro non riconosciuto.");
        if(book.grades.Count>500 || book.subjects.Count>60)
            throw new InvalidDataException("Il registro supporta 500 voti e 60 materie.");
        if(book.grades.Any(g=>g==null || string.IsNullOrWhiteSpace(g.id) || string.IsNullOrWhiteSpace(g.subject) || g.value<2 || g.value>10 ||
           !DateOnly.TryParseExact(g.date,"yyyy-MM-dd",out _)) || book.subjects.Any(string.IsNullOrWhiteSpace))
            throw new InvalidDataException("Il registro contiene voti o materie non validi.");
    }
    internal void Save(Book next)
    {
        next=next with {savedAt=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()};
        Validate(next);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp=path+".tmp";
        try {File.WriteAllText(temp,JsonSerializer.Serialize(next)); File.Move(temp,path,true);}
        finally {if(File.Exists(temp)) File.Delete(temp);}
        Book=next;
    }
    internal void Clear()
    {
        if(Directory.Exists(Path.GetDirectoryName(path))) {File.Delete(path+".tmp"); File.Delete(path);} Book=Book.Empty();
    }
}
