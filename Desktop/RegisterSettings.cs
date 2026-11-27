using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;

namespace RegistroVoti;

internal sealed partial class RegisterWindow
{
    private static string ErrorText(Exception ex) => ex is InvalidDataException or InvalidOperationException
        ? ex.Message : "Operazione non riuscita. Controlla la connessione o riprova.";

    private async Task ChangeBook(Func<Book,Book> update)
    {
        if(account!=null) await account.Change(update);
        else
        {
            var local=register??throw new InvalidOperationException("Registro locale non disponibile.");
            var next=update(local.Book);
            if(!ReferenceEquals(local.Book,next)) local.Save(next);
        }
    }
    private async Task Apply(Func<Book,Book> update,string success)
    {
        if(!Editable) return;
        busy=true;
        Render();
        try { await ChangeBook(update); message=success; }
        catch(Exception ex) { message=ErrorText(ex); }
        finally { busy=false; Render(); }
    }
    private async Task<bool> Confirm(string title)
    {
        var dialog=Dialog(title,"Conferma per procedere.");
        dialog.PrimaryButtonText="Conferma";
        return await dialog.ShowAsync()==ContentDialogResult.Primary;
    }
    private void SchoolControls(StackPanel panel)
    {
        panel.Children.Add(Text("Registro scolastico",22));
        var date=new TextBox { Header="Fine primo quadrimestre", Text=ActiveBook.settings.cutoff };
        var mode=new ComboBox { Header="Media generale", ItemsSource=new[]{"Media per materia","Media di tutti i voti"},
            SelectedIndex=ActiveBook.settings.mode=="all"?1:0 };
        var save=Button("Salva impostazioni scolastiche");
        save.IsEnabled=Editable;
        save.Click+=async (_,_)=>{
            if(!DateOnly.TryParseExact(date.Text,"yyyy-MM-dd",out _))
            { message="Inserisci la data nel formato AAAA-MM-GG."; Render(); return; }
            await Apply(book=>book with { settings=new(date.Text,mode.SelectedIndex==1?"all":"subjects") },"Impostazioni salvate.");
        };
        panel.Children.Add(date);
        panel.Children.Add(mode);
        panel.Children.Add(save);
        var subject=new TextBox { Header="Nuova materia", MaxLength=40 };
        var add=Button("Aggiungi materia");
        add.IsEnabled=Editable;
        add.Click+=async (_,_)=>{
            var name=subject.Text.Trim();
            if(name.Length==0) return;
            await Apply(book=>book.subjects.Any(s=>Core.SameSubject(s,name))
                ?throw new InvalidOperationException("Materia già presente.")
                :book with { subjects=[..book.subjects,name] },"Materia aggiunta.");
        };
        panel.Children.Add(subject);
        panel.Children.Add(add);
        var unused=new ComboBox { Header="Materia senza voti", ItemsSource=ActiveBook.subjects
            .Where(s=>!ActiveBook.grades.Any(g=>g.subject==s)).ToList() };
        var remove=Button("Rimuovi materia senza voti");
        remove.IsEnabled=false;
        unused.SelectionChanged+=(_,_)=>remove.IsEnabled=Editable && unused.SelectedItem!=null;
        remove.Click+=async (_,_)=>{
            if(unused.SelectedItem is not string name || !await Confirm($"Rimuovere {name}?")) return;
            await Apply(book=>book.grades.Any(g=>g.subject==name)
                ?throw new InvalidOperationException("La materia contiene voti.")
                :book with { subjects=book.subjects.Where(s=>s!=name).ToList() },"Materia rimossa.");
        };
        panel.Children.Add(unused);
        panel.Children.Add(remove);
    }

    private void BackupControls(StackPanel panel)
    {
        panel.Children.Add(Text("Backup e dati",22));
        var export=Button("Scarica una copia JSON");
        export.Click+=async (_,_)=>{
            try
            {
                var picker=new FileSavePicker { SuggestedFileName=$"registro-voti-{DateTime.Today:yyyy-MM-dd}" };
                picker.FileTypeChoices.Add("Registro JSON",new List<string>{".json"});
                WinRT.Interop.InitializeWithWindow.Initialize(picker,WinRT.Interop.WindowNative.GetWindowHandle(this));
                var file=await picker.PickSaveFileAsync();
                if(file==null) return;
                await Windows.Storage.FileIO.WriteTextAsync(file,System.Text.Json.JsonSerializer.Serialize(ActiveBook));
                message="Backup esportato.";
            }
            catch(Exception ex) { message=ErrorText(ex); }
            Render();
        };
        var import=Button("Carica da un file");
        import.IsEnabled=Editable;
        import.Click+=async (_,_)=>{
            try
            {
                var picker=new FileOpenPicker();
                picker.FileTypeFilter.Add(".json");
                WinRT.Interop.InitializeWithWindow.Initialize(picker,WinRT.Interop.WindowNative.GetWindowHandle(this));
                var file=await picker.PickSingleFileAsync();
                if(file==null) return;
                if((await file.GetBasicPropertiesAsync()).Size>2_000_000)
                    throw new InvalidDataException("Il backup supera la dimensione supportata.");
                var book=Register.Read(await Windows.Storage.FileIO.ReadTextAsync(file));
                if(!await Confirm("Sostituire il registro con il backup selezionato?")) return;
                await Apply(_=>book,"Backup importato.");
                if(account==null && message=="Backup importato.") { HideDemo(); Render(); }
            }
            catch { message="Impossibile importare il backup. Controlla il formato del file."; Render(); }
        };
        var clear=Button("Elimina tutti i voti");
        clear.IsEnabled=Editable;
        clear.Click+=async (_,_)=>{
            if(!await Confirm("Eliminare tutti i voti?")) return;
            await Apply(book=>book with { grades=[], demo=false },"Voti eliminati.");
            if(account==null && message=="Voti eliminati.") { HideDemo(); Render(); }
        };
        panel.Children.Add(export);
        panel.Children.Add(import);
        panel.Children.Add(clear);
        if(account is { } session)
        {
            var refresh=Button("Aggiorna dal cloud");
            refresh.IsEnabled=!busy;
            refresh.Click+=async (_,_)=>{
                busy=true;
                Render();
                try { await session.Reload(); message="Registro aggiornato."; }
                catch(Exception ex) { message=ErrorText(ex); }
                finally { busy=false; Render(); }
            };
            panel.Children.Add(refresh);
        }
    }

    private async Task DeleteAccount()
    {
        if(account is not { } session || busy) return;
        var fields=Column();
        var password=new PasswordBox { Header="Password attuale" };
        var status=Text("",15);
        fields.Children.Add(Text("Elimina definitivamente l’account e il registro cloud. I backup esportati restano nei file scelti.",15));
        if(!session.Google) fields.Children.Add(password);
        else fields.Children.Add(Text("Conferma nuovamente il tuo account Google.",15));
        fields.Children.Add(status);
        var dialog=Dialog("Elimina account e dati",fields);
        dialog.PrimaryButtonText="Elimina definitivamente";
        dialog.PrimaryButtonClick+=async (_,e)=>{
            if(!session.Google && password.Password.Length==0) { e.Cancel=true; status.Text="Inserisci la password attuale."; return; }
            var deferral=e.GetDeferral();
            try { await session.Delete(password.Password); account=null; if(ForgetSession()) message="Account eliminato."; }
            catch(Exception ex) { e.Cancel=true; status.Text=ErrorText(ex); }
            finally { deferral.Complete(); }
        };
        if(await dialog.ShowAsync()==ContentDialogResult.Primary) Render();
    }

    private static int textScale;
    private static bool dark;
    private string palette="Oceano";
    private readonly record struct Appearance(bool Dark,int Text,string Palette);
    private string AppearanceFile => System.IO.Path.Combine(profile,"aspetto.json");
    private void LoadAppearance()
    {
        try
        {
            if(!File.Exists(AppearanceFile)) return;
            var options=System.Text.Json.JsonSerializer.Deserialize<Appearance>(File.ReadAllText(AppearanceFile));
            dark=options.Dark;
            textScale=Math.Clamp(options.Text,0,2);
            palette=options.Palette;
        }
        catch { }
    }
    private void ApplyAppearance()
    {
        layout.RequestedTheme=dark?ElementTheme.Dark:ElementTheme.Light;
        var end=palette switch {
            "Bosco"=>Brush(86,135,119).Color, "Prugna"=>Brush(137,102,140).Color,
            "Tramonto"=>Brush(169,102,71).Color, _=>Brush(85,124,147).Color
        };
        layout.Background=new Microsoft.UI.Xaml.Media.LinearGradientBrush { StartPoint=new(0,0),EndPoint=new(1,0),
            GradientStops={new(){Color=Brush(8,32,62).Color,Offset=0},new(){Color=end,Offset=1}} };
    }
    private void AppearanceControls(StackPanel panel)
    {
        panel.Children.Add(Text("Aspetto",22));
        var theme=new ComboBox { Header="Tema", ItemsSource=new[]{"Chiaro","Scuro"}, SelectedIndex=dark?1:0 };
        var colors=new ComboBox { Header="Gradiente", ItemsSource=new[]{"Oceano","Bosco","Prugna","Tramonto"}, SelectedItem=palette };
        var font=new ComboBox { Header="Testo", ItemsSource=new[]{"Standard","Grande","Molto grande"}, SelectedIndex=textScale };
        var save=Button("Applica aspetto");
        save.Click+=(_,_)=>{
            dark=theme.SelectedIndex==1;
            palette=colors.SelectedItem as string??"Oceano";
            textScale=font.SelectedIndex;
            try { Directory.CreateDirectory(profile); File.WriteAllText(AppearanceFile,System.Text.Json.JsonSerializer.Serialize(new Appearance(dark,textScale,palette))); }
            catch { message="Preferenze applicate per questa sessione."; }
            Render();
        };
        panel.Children.Add(theme);
        panel.Children.Add(colors);
        panel.Children.Add(font);
        panel.Children.Add(save);
    }
}
