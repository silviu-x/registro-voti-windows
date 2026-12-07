using Windows.Storage;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Streams;
namespace RegistroVoti;
internal static class Verification
{
    // Expects a synthetic image with one line: "Matematica 7 Orale 04/11/2026".
    internal static async Task Run(string image,string directory)
    {
        if(!Directory.Exists(directory) || Directory.EnumerateFileSystemEntries(directory).Any())
            throw new InvalidOperationException("La verifica richiede una cartella vuota dedicata.");
        using var input=await (await StorageFile.GetFileFromPathAsync(Path.GetFullPath(image))).OpenReadAsync();
        var sample=new DataPackage();
        sample.SetBitmap(RandomAccessStreamReference.CreateFromStream(input));
        using var pasted=await Screenshots.ImageFromClipboardAsync(sample.GetView());
        var rows=await Screenshots.ReadAsync(pasted);
        var empty=new DataPackage();
        empty.SetText("Test");
        try { using var unexpected=await Screenshots.ImageFromClipboardAsync(empty.GetView()); throw new Exception("Testo accettato come immagine."); }
        catch(InvalidDataException) { }
        var grade=rows.Select(Core.Parse).OfType<Grade>().Single();
        var register=new Register(directory);
        if(grade.subject!="Matematica" || grade.value!=7 || grade.date!="2026-11-04" || grade.type!="Orale" ||
            register.Add([grade])!=1 || new Register(directory).Add([grade])!=0)
            throw new InvalidOperationException("Verifica OCR, persistenza o duplicati fallita.");
        var second=grade with {id=Guid.NewGuid().ToString(),subject="Italiano",value=9,label="9"};
        var third=second with {id=Guid.NewGuid().ToString(),date="2026-11-05"};
        if(register.Add([second,third,second with {subject="Lingua e letteratura italiana"}])!=2 ||
            Core.Average(register.Book)!=8 ||
            Math.Abs(Core.Average(register.Book with {settings=new("2027-01-31","all")})-25.0/3)>0.000001)
            throw new InvalidOperationException("Verifica alias materia o medie fallita.");
        var backup=System.Text.Json.JsonSerializer.Serialize(register.Book);
        var restored=Register.ReadBackup(backup);
        var legacy=System.Text.Json.JsonSerializer.Serialize(restored with {grades=[grade,grade]});
        if(Register.Read(legacy).grades.Count!=2) throw new Exception("Caricamento del formato precedente fallito.");
        try { Register.ReadBackup(legacy); throw new Exception("Backup con ID ripetuti accettato."); }
        catch(InvalidDataException) { }
        var repeat=grade with {id="retry-id",note="nota"};
        var once=Register.SaveGrade(restored,null,repeat);
        if(!ReferenceEquals(once,Register.SaveGrade(once,null,repeat)) ||
            Register.SaveGrade(once,null,repeat with {id="separate-id"}).grades.Count!=5)
            throw new InvalidOperationException("Verifica del salvataggio ripetuto fallita.");
        using var tooLarge=new InMemoryRandomAccessStream();
        tooLarge.Size=64UL*1024*1024+1;
        try { await Screenshots.ReadAsync(tooLarge); throw new Exception("Immagine fuori limite accettata."); }
        catch(InvalidDataException) { }
        if(System.Text.Json.JsonSerializer.Serialize(restored)!=backup)
            throw new InvalidOperationException("Il backup non conserva il registro.");
        register.Clear();
        register.Save(restored);
        if(new Register(directory).Book.grades.Count!=3)
            throw new InvalidOperationException("Ripristino del backup fallito.");
        register.Clear();
    }
}
