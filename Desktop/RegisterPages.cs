using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace RegistroVoti;
internal sealed partial class RegisterWindow
{
    private StackPanel Grades(IEnumerable<Grade> grades,string? title=null)
    {
        var panel=Column(8);
        if(title!=null) panel.Children.Add(Text(title,22));
        int count=0;
        foreach(var grade in grades)
        {
            var row=new Grid { ColumnSpacing=10 };
            row.ColumnDefinitions.Add(new() { Width=GridLength.Auto });
            row.ColumnDefinitions.Add(new() { Width=new(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new() { Width=GridLength.Auto });
            var score=Text(grade.label,16);
            score.Foreground=Accent;
            score.FontWeight=Microsoft.UI.Text.FontWeights.Bold;
            score.HorizontalAlignment=HorizontalAlignment.Center;
            score.VerticalAlignment=VerticalAlignment.Center;
            row.Children.Add(new Border { Width=52, MinHeight=44, CornerRadius=new(12), Background=Variant, Child=score });
            var details=Column(2);
            var name=Text(grade.subject,16);
            name.FontWeight=Microsoft.UI.Text.FontWeights.SemiBold;
            details.Children.Add(name);
            string day=DateOnly.TryParse(grade.date,out var date) ? date.ToString("dd/MM/yyyy",Italian) : grade.date;
            var metadata=Text($"{day} · {grade.type}",12);
            metadata.Foreground=SecondaryInk;
            details.Children.Add(metadata);
            if(!string.IsNullOrWhiteSpace(grade.note)) details.Children.Add(Text(grade.note,12));
            Grid.SetColumn(details,1);
            row.Children.Add(details);
            if(Editable && !grade.demo)
            {
                var menu=new MenuFlyout();
                var edit=new MenuFlyoutItem { Text="Modifica" };
                edit.Click+=async (_,_)=>await NewGrade(grade);
                var delete=new MenuFlyoutItem { Text="Elimina" };
                delete.Click+=async (_,_)=>{
                    if(await Confirm("Eliminare questo voto?"))
                        await Apply(book=>book.grades.Contains(grade) ? book with { grades=book.grades.Where(g=>g.id!=grade.id).ToList() } : throw new InvalidOperationException("Il voto è cambiato. Riaprilo."),"Voto eliminato.");
                };
                menu.Items.Add(edit);
                menu.Items.Add(delete);
                var actions=Button("⋮");
                actions.Padding=new(14, 4, 14, 4);
                actions.Background=new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
                actions.BorderThickness=new(0);
                actions.Flyout=menu;
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(actions,"Azioni voto");
                Grid.SetColumn(actions,2);
                row.Children.Add(actions);
            }
            panel.Children.Add(new Border { CornerRadius=new(12), Background=Container, Padding=new(8), Child=row });
            count++;
        }
        if(count==0) panel.Children.Add(Text("Nessun voto nel periodo.",15));
        return panel;
    }

    private string? subjectDetail;
    private string? subjectFilter;
    private string? typeFilter;

    private StackPanel Subjects(Book book)
    {
        var panel=Column();
        panel.Children.Add(Text("Medie per materia",22));
        var names = section == "Panoramica"
            ? book.subjects.OrderByDescending(name => book.grades.Where(g => g.subject == name).Select(g => g.value).DefaultIfEmpty(-1).Average())
            : book.subjects.AsEnumerable();
        foreach(var name in names)
        {
            var grades=book.grades.Where(g=>g.subject==name).ToList();
            var row=Column(4);
            var summary=Button($"{name} · {Average(book with { grades=grades })} · {grades.Count} voti");
            summary.HorizontalAlignment=HorizontalAlignment.Stretch;
            summary.HorizontalContentAlignment=HorizontalAlignment.Left;
            summary.Click+=(_,_)=>{
                subjectDetail=section=="Materie" && subjectDetail==name?null:name;
                section="Materie";
                Render();
            };
            row.Children.Add(summary);
            if(section=="Materie" && subjectDetail==name)
            {
                var subjectBook=book with { grades=grades };
                row.Children.Add(Trend(subjectBook, subject: true));
                if(grades.Count>0)
                {
                    double needed=6*(grades.Count+1)-grades.Sum(g=>g.value);
                    row.Children.Add(Text($"Prossimo voto per arrivare a 6 · {TargetLabel(needed)}",15));
                }
                row.Children.Add(Grades(grades.OrderByDescending(g=>g.date),"Voti della materia"));
            }
            panel.Children.Add(row);
        }
        if(book.subjects.Count==0) panel.Children.Add(Text("Aggiungi un voto per iniziare.",15));
        return panel;
    }

    private StackPanel ScreenshotActions(Func<bool,Task> open)
    {
        var actions=Row();
        var choose=Button("Scegli screenshot");
        var paste=Button("Incolla immagine");
        choose.IsEnabled=paste.IsEnabled=Editable;
        choose.Click+=async (_,_)=>await open(false);
        paste.Click+=async (_,_)=>await open(true);
        actions.Children.Add(choose);
        actions.Children.Add(paste);
        return actions;
    }

    private void ShowGrades(StackPanel page,Book book)
    {
        var panel=Column();
        panel.Children.Add(ScreenshotActions(Import));
        panel.Children.Add(Text("L’importazione avviene sul PC. Puoi incollare con Ctrl+V in questa schermata.",14));
        var filters=Row();
        List<string> subjects=["Tutte",..book.subjects];
        var subject=new ComboBox { Header="Materia", ItemsSource=subjects, SelectedIndex=Math.Max(0,subjects.IndexOf(subjectFilter??"")) };
        var kinds=new[]{"Tutte"}.Concat(Core.Types).ToList();
        var kind=new ComboBox { Header="Tipo di prova", ItemsSource=kinds, SelectedIndex=Math.Max(0,kinds.IndexOf(typeFilter??"")) };
        filters.Children.Add(subject);
        filters.Children.Add(kind);
        panel.Children.Add(filters);
        var list=Column();
        void Filter()
        {
            subjectFilter=subject.SelectedIndex>0?subject.SelectedItem as string:null;
            typeFilter=kind.SelectedIndex>0?kind.SelectedItem as string:null;
            list.Children.Clear();
            list.Children.Add(Grades(book.grades.Where(g=>(subjectFilter==null || g.subject==subjectFilter) &&
                (typeFilter==null || g.type==typeFilter)).OrderByDescending(g=>g.date).ThenByDescending(g=>g.ts),"Voti"));
        }
        subject.SelectionChanged+=(_,_)=>Filter();
        kind.SelectionChanged+=(_,_)=>Filter();
        Filter();
        page.Children.Add(Card(panel));
        page.Children.Add(Card(list));
    }

    private static StackPanel Report(Book book)
    {
        var panel=Column();
        panel.Children.Add(Text("Riepilogo generale",24));
        var periods=new[]{("1° quadr.",book.grades.Where(g=>FirstTerm(g,book)).ToList()),
                          ("2° quadr.",book.grades.Where(g=>!FirstTerm(g,book)).ToList()),("Anno",book.grades)};
        foreach(var (name,grades) in periods) panel.Children.Add(Text($"{name} · {Average(book with { grades=grades })}",16));
        panel.Children.Add(Text("Pagella per materia",24));
        foreach(var name in book.subjects)
        {
            var rows=Column(6);
            rows.Children.Add(Text(name,20));
            rows.Children.Add(ReportRow("Periodo","Media","Voto stimato",true));
            foreach(var (term,entries) in periods)
            {
                var grades=entries.Where(g=>g.subject==name).ToList();
                var average=Core.Average(book with { grades=grades });
                string mark=double.IsFinite(average)?Math.Round(average,MidpointRounding.AwayFromZero).ToString():"—";
                rows.Children.Add(ReportRow(term,Average(book with { grades=grades }),mark));
            }
            panel.Children.Add(new Border { Background=Container, CornerRadius=new(12), Padding=new(12), Child=rows });
        }
        return panel;
    }

    private static Grid ReportRow(string period, string mean, string estimate, bool heading=false)
    {
        var row=new Grid { ColumnSpacing=8 };
        var values=new[]{period,mean,estimate};
        for(int i=0;i<values.Length;i++)
        {
            row.ColumnDefinitions.Add(new() { Width=new(i==0?1.3:1,GridUnitType.Star) });
            var label=Text(values[i],heading?12:16);
            label.TextAlignment=i==0?TextAlignment.Left:TextAlignment.Right;
            if(i==2) label.Foreground=Accent;
            Grid.SetColumn(label,i);
            row.Children.Add(label);
        }
        return row;
    }

    private static string TargetLabel(double needed) => needed<=2.000000001?"Basta il voto minimo":
        needed>10.000000001?"Obiettivo irraggiungibile":(Math.Ceiling(needed*4-1e-9)/4).ToString("0.##",System.Globalization.CultureInfo.GetCultureInfo("it-IT"));

    private static StackPanel Simulator(Book book)
    {
        var panel=Column();
        var subject=new ComboBox { Header="Materia", ItemsSource=book.subjects, SelectedIndex=0, MinWidth=220 };
        var value=new TextBox { Header="Voto ipotetico", PlaceholderText="Es. 7½", MaxLength=8 };
        var result=Text("",16);
        var calculate=Button("Calcola media");
        calculate.Click+=(_,_)=>{
            if(subject.SelectedItem is not string name) { result.Text="Aggiungi prima una materia."; return; }
            var test=Core.Parse(new(name,value.Text,DateTime.Today.ToString("yyyy-MM-dd"),"Scritto"));
            if(test==null) { result.Text="Inserisci un voto da 2 a 10."; return; }
            var selected=book.grades.Where(g=>g.subject==name).ToList();
            result.Text=$"Media di {name} · {Average(book with { grades=selected })} → {Average(book with { grades=[..selected,test] })}\n"+
                $"Media generale · {Average(book)} → {Average(book with { grades=[..book.grades,test] })}";
        };
        var target=new TextBox { Header="Media da raggiungere", Text="7" };
        var goal=new ComboBox { Header="Obiettivo",ItemsSource=new[]{"Materia","Media generale"},SelectedIndex=0 };
        var needed=Text("",16);
        var compute=Button("Calcola voti necessari");
        compute.Click+=(_,_)=>{
            if(subject.SelectedItem is not string name || !double.TryParse(target.Text.Replace(',','.'),System.Globalization.NumberStyles.AllowDecimalPoint,
                System.Globalization.CultureInfo.InvariantCulture,out double number) || number is <2 or >10)
            { needed.Text="Scegli una materia e inserisci una media da 2 a 10."; return; }
            var selected=book.grades.Where(g=>g.subject==name).ToList();
            var other=book.grades.Where(g=>g.subject!=name).GroupBy(g=>g.subject).ToList();
            needed.Text=string.Join("\n",Enumerable.Range(1,3).Select(n=>{
                double score=goal.SelectedIndex==0?(number*(selected.Count+n)-selected.Sum(g=>g.value))/n:
                    book.settings.mode=="all"?(number*(book.grades.Count+n)-book.grades.Sum(g=>g.value))/n:
                    ((number*(other.Count+1)-other.Sum(g=>g.Average(x=>x.value)))*(selected.Count+n)-selected.Sum(g=>g.value))/n;
                return $"Con {n} {(n==1?"voto":"voti uguali")} · {TargetLabel(score)}";
            }));
        };
        foreach(var control in new UIElement[]{Text("E se prendo…",24),subject,value,calculate,result,
            Text("Che voto mi serve?",24),goal,target,compute,needed}) panel.Children.Add(control);
        return panel;
    }

    private void ShowPreferences(StackPanel page)
    {
        var school=Column();
        SchoolControls(school);
        BackupControls(school);
        page.Children.Add(Card(school));

        var appearance=Column();
        AppearanceControls(appearance);
        page.Children.Add(Card(appearance));

        var panel=Column();
        panel.Children.Add(Text("Account",22));
        panel.Children.Add(Text(account?.Email??"Ospite · su questo dispositivo",14));
        var access=Button(account==null?"Accedi":"Esci");
        access.IsEnabled=!busy;
        access.Click+=(_,_)=>{
            if(account!=null)
            {
                if(!ForgetSession()) { Render(); return; }
                account=null;
                message="";
                Render();
            }
            Login();
        };
        panel.Children.Add(access);
        var privacy=Button("Privacy e dati");
        privacy.Click+=async (_,_)=>await Dialog("Privacy e dati",PrivacyText()).ShowAsync();
        panel.Children.Add(privacy);
        if(account!=null)
        {
            var delete=Button("Elimina account e dati");
            delete.Click+=async (_,_)=>await DeleteAccount();
            panel.Children.Add(delete);
        }
        page.Children.Add(Card(panel));
    }

    private ScrollViewer PrivacyText() => new()
    {
        MaxHeight=360,
        Content=Text(File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory,"Privacy.txt")),15)
    };

    private string SessionFile => System.IO.Path.Combine(profile,"sessione-protetta.dat");
    private string PrivacyFile => System.IO.Path.Combine(profile,"privacy-v4");
    private bool ForgetSession()
    {
        try { if(File.Exists(SessionFile)) File.Delete(SessionFile); return true; }
        catch { message="Impossibile rimuovere la sessione salvata dal dispositivo."; return false; }
    }

    private async Task OpenSession()
    {
        if(File.Exists(PrivacyFile) && File.Exists(SessionFile))
        {
            busy=true;
            try { account=await FirebaseAccount.Resume(SessionFile); }
            catch { message="Sessione online non disponibile. Puoi accedere di nuovo o continuare come ospite."; }
            finally { busy=false; }
            if(account!=null) { Render(); return; }
        }
        Login();
    }

    private void Login()
    {
        if(loginOpen || busy) return;
        loginOpen=true;
        resizePage=null;
        layout.Children.Clear();
        layout.RowDefinitions.Clear();
        layout.ColumnDefinitions.Clear();

        var page=Column(16);
        page.MaxWidth=500;
        page.Margin=new(24,32,24,32);
        var title=Text("Accedi a Registro Voti",28);
        title.FontWeight=Microsoft.UI.Text.FontWeights.Bold;
        page.Children.Add(title);
        var fields=Column();
        page.Children.Add(Card(fields));
        layout.Children.Add(new ScrollViewer { Content=page, HorizontalContentAlignment=HorizontalAlignment.Stretch });

        void ShowForm()
        {
            fields.Children.Clear();
            var email=new TextBox { Header="Email", CornerRadius=new(24), MinHeight=48,
                InputScope=new Microsoft.UI.Xaml.Input.InputScope
                {
                    Names={ new Microsoft.UI.Xaml.Input.InputScopeName(Microsoft.UI.Xaml.Input.InputScopeNameValue.EmailSmtpAddress) }
                }
            };
            var password=new PasswordBox { Header="Password", CornerRadius=new(24), MinHeight=48 };
            var create=new CheckBox { Content="Crea un account" };
            var access=Button("Accedi",primary:true);
            var reset=Button("Recupera password");
            var google=Button("Continua con Google");
            var guest=Button("Continua come ospite");
            var feedback=Text(message,15);
            foreach(var button in new[]{access,reset,google,guest})
                button.HorizontalAlignment=HorizontalAlignment.Stretch;
            Control[] inputs=[email,password,create,access,reset,google,guest];
            foreach(var field in inputs)
                fields.Children.Add(field);
            fields.Children.Add(feedback);

            async Task RunRequest(Func<Task> request)
            {
                foreach(var field in inputs) field.IsEnabled=false;
                feedback.Text="";
                try { await request(); }
                catch(Exception ex) { feedback.Text=ErrorText(ex); }
                finally { foreach(var field in inputs) field.IsEnabled=true; }
            }

            guest.Click+=(_,_)=>FinishLogin();
            create.Checked+=(_,_)=>access.Content="Registrati";
            create.Unchecked+=(_,_)=>access.Content="Accedi";
            access.Click+=async (_,_)=>{
                var address=email.Text.Trim();
                if(!System.Net.Mail.MailAddress.TryCreate(address,out _) || password.Password.Length==0)
                { feedback.Text="Inserisci email e password."; return; }
                await RunRequest(async ()=>{
                    account=create.IsChecked==true ? await FirebaseAccount.SignUp(address,password.Password) : await FirebaseAccount.SignIn(address,password.Password);
                    password.Password="";
                    await RememberLogin();
                });
            };
            google.Click+=async (_,_)=>await RunRequest(async ()=>{
                account=await FirebaseAccount.SignInGoogle();
                await RememberLogin();
            });
            reset.Click+=async (_,_)=>{
                var address=email.Text.Trim();
                if(!System.Net.Mail.MailAddress.TryCreate(address,out _)) { feedback.Text="Inserisci l’indirizzo email."; return; }
                await RunRequest(async ()=>{
                    await FirebaseAccount.Reset(address);
                    feedback.Text="Se l’indirizzo è registrato, controlla la posta.";
                });
            };
        }

        if(File.Exists(PrivacyFile)) { ShowForm(); return; }
        fields.Children.Add(Text("Privacy e dati",22));
        fields.Children.Add(PrivacyText());
        var accept=Button("Ho letto e accetto",primary:true);
        accept.Click+=(_,_)=>{
            try
            {
                Directory.CreateDirectory(profile);
                File.WriteAllText(PrivacyFile,"1");
            }
            catch(IOException) { }
            catch(UnauthorizedAccessException) { }
            ShowForm();
        };
        fields.Children.Add(accept);
    }

    private async Task RememberLogin()
    {
        message="";
        if(File.Exists(PrivacyFile))
        {
            try { await account!.Remember(SessionFile); }
            catch { message="Accesso riuscito. La sessione è disponibile fino alla chiusura."; }
        }
        FinishLogin();
    }

    private void FinishLogin()
    {
        loginOpen=false;
        section="Panoramica";
        period=0;
        Render();
    }

    private async Task NewGrade(Grade? previous=null)
    {
        if(!Editable) return;
        bool again;
        do
        {
            var fields=Column();
            var subject=new TextBox { Header="Materia", MaxLength=40, Text=previous?.subject??"" };
            var grade=new TextBox { Header="Voto", MaxLength=8, Text=previous?.label??"" };
            var date=new TextBox { Header="Data (AAAA-MM-GG)", Text=previous?.date??DateTime.Today.ToString("yyyy-MM-dd"), MaxLength=10 };
            var kind=new ComboBox { Header="Tipo di prova", ItemsSource=Core.Types, SelectedItem=previous?.type??"Scritto" };
            var note=new TextBox { Header="Nota", Text=previous?.note??"", MaxLength=250,
                AcceptsReturn=true, TextWrapping=TextWrapping.Wrap, MaxHeight=110 };
            var repeat=new CheckBox { Content="Inserisci un altro voto dopo il salvataggio", IsChecked=false };
            var feedback=Text("",15);
            var attemptId=Guid.NewGuid().ToString();
            var startedAt=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            bool saving=false, discard=false;
            (string,string,string,object?,string) Values() => (subject.Text,grade.Text,date.Text,kind.SelectedItem,note.Text);
            var initial=Values();
            var discardPanel=Column();
            discardPanel.Visibility=Visibility.Collapsed;
            discardPanel.Children.Add(Text("Scartare la bozza?",16));
            var keep=Button("Continua a scrivere");
            var abandon=Button("Scarta");
            discardPanel.Children.Add(keep);
            discardPanel.Children.Add(abandon);
            foreach(var item in new Control[]{subject,grade,date,kind,note,repeat})
                item.FontSize=14*(1+.15*textScale);
            foreach(var item in new UIElement[]{subject,grade,date,kind,note}) fields.Children.Add(item);
            if(previous==null) fields.Children.Add(repeat);
            fields.Children.Add(feedback);
            fields.Children.Add(discardPanel);
            var dialog=Dialog(previous==null?"Nuovo voto":"Modifica voto",new ScrollViewer { Content=fields, MaxHeight=470 });
            bool? fromClipboard=null;
            keep.Click+=(_,_)=>discardPanel.Visibility=Visibility.Collapsed;
            abandon.Click+=(_,_)=>{discard=true;dialog.Hide();};
            dialog.Closing+=(_,e)=>{
                if(saving) { e.Cancel=true; return; }
                if(e.Result!=ContentDialogResult.Primary && fromClipboard==null && !discard && Values()!=initial)
                {
                    e.Cancel=true;
                    discardPanel.Visibility=Visibility.Visible;
                    keep.StartBringIntoView();
                    keep.Focus(FocusState.Programmatic);
                }
            };
            if(previous==null)
            {
                fields.Children.Insert(0,ScreenshotActions(clipboard=>{
                    if(saving) return Task.CompletedTask;
                    fromClipboard=clipboard;
                    dialog.Hide();
                    return Task.CompletedTask;
                }));
            }
            dialog.PrimaryButtonText="Salva";
            dialog.PrimaryButtonClick+=async (_,e)=>{
                if(saving) { e.Cancel=true; return; }
                var parsed=Core.Parse(new(subject.Text,grade.Text,date.Text,(string)kind.SelectedItem));
                if(parsed==null) { feedback.Text="Controlla materia, voto e data."; e.Cancel=true; return; }
                var deferral=e.GetDeferral();
                saving=true;
                dialog.IsPrimaryButtonEnabled=false;
                foreach(var field in fields.Children.OfType<Control>()) field.IsEnabled=false;
                feedback.Text="Salvataggio in corso…";
                try
                {
                    var entry=parsed with { id=previous?.id??attemptId, ts=previous?.ts??startedAt, note=note.Text.Trim() };
                    await ChangeBook(book=>Register.SaveGrade(book,previous,entry));
                    if(account==null) HideDemo();
                    message="Voto salvato.";
                }
                catch(Exception ex) { feedback.Text=ErrorText(ex); e.Cancel=true; }
                finally
                {
                    saving=false;
                    dialog.IsPrimaryButtonEnabled=true;
                    foreach(var field in fields.Children.OfType<Control>()) field.IsEnabled=true;
                    deferral.Complete();
                }
            };
            bool saved;
            while(true)
            {
                fromClipboard=null;
                saved=await dialog.ShowAsync()==ContentDialogResult.Primary;
                if(fromClipboard is not bool clipboard) break;
                var before=message;
                if(await Import(clipboard) && Values()==initial) return;
                if(message!=before) feedback.Text=message;
            }
            again=saved && repeat.IsChecked==true;
            if(saved) Render();
        } while(again);
    }
}
