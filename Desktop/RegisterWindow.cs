using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;
using Windows.System;
using Microsoft.UI.Xaml.Input;
using System.Text.Json;

namespace RegistroVoti;
internal sealed partial class RegisterWindow : Window
{
    private static readonly string[] Sections = ["Panoramica", "Materie", "Voti", "Pagella", "Simulatore", "Impostazioni"];
    private readonly Grid layout = new() { RequestedTheme = ElementTheme.Light };
    private readonly string profile = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RegistroVotiDesktop");
    private readonly Book examples = JsonSerializer.Deserialize<Book>(File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "Demo.json")))!;
    private Register? register;
    private FirebaseAccount? account;
    private bool showDemo, busy, loginOpen;
    private int openDialogs;
    private bool refreshing;
    private string section = "Panoramica";
    private string message = "";
    private int period;
    private static SolidColorBrush Brush(byte r, byte g, byte b) => new(Color.FromArgb(255, r, g, b));
    private static TextBlock Text(string value, double size) => new()
    {
        Text = value, FontSize = size*(1+0.15*textScale), TextWrapping = TextWrapping.Wrap, Foreground = dark?Brush(237,244,248):Brush(8,32,62)
    };
    private static Button Button(string text) => new() { Content = text };
    private static Border Card(StackPanel panel) => new()
    {
        Background = dark?Brush(24,45,65):Brush(242,246,248), CornerRadius = new(22), Padding = new(24), Child = panel
    };
    private static StackPanel Column(double spacing = 12) => new() { Spacing = spacing };
    private static StackPanel Row() => new() { Orientation = Orientation.Horizontal, Spacing = 8 };
    private Book ActiveBook => account?.Book ?? (showDemo ? examples : register?.Book ?? Book.Empty());
    private bool Editable => (register != null || account != null) && !busy;

    internal RegisterWindow(string? testProfile = null)
    {
        if (testProfile != null) profile = testProfile;
        Title = "Registro Voti";
        AppWindow.Resize(new(1180, 820));
        layout.Background = new LinearGradientBrush { StartPoint = new(0,0), EndPoint = new(1,0),
            GradientStops = { new() { Color = Color.FromArgb(255,8,32,62), Offset = 0 },
                              new() { Color = Color.FromArgb(255,85,124,147), Offset = 1 } } };
        layout.Loaded+=StartSession;
        Content = layout;
        var pasteKey = new KeyboardAccelerator { Key = VirtualKey.V, Modifiers = VirtualKeyModifiers.Control };
        pasteKey.ScopeOwner = layout;
        pasteKey.Invoked += async (_, e) =>
        {
            if (!Editable || loginOpen || section != "Voti") return;
            e.Handled = true;
            await Import(true);
        };
        layout.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
        layout.KeyboardAccelerators.Add(pasteKey);
        try
        {
            register = new Register(profile);
            showDemo = register.Book.grades.Count == 0 && !File.Exists(System.IO.Path.Combine(profile, "demo-chiusa"));
        }
        catch { message = "Impossibile aprire il registro locale. I dati esistenti sono conservati."; }
        var sync=DispatcherQueue.CreateTimer();
        sync.Interval=TimeSpan.FromSeconds(10);
        sync.Tick+=async (_,_)=>{
            if(account is not { } session || busy || refreshing || loginOpen || openDialogs>0) return;
            refreshing=true;
            var previous=session.Book;
            try
            {
                await session.Reload();
                if(ReferenceEquals(account,session) && !busy && openDialogs==0 &&
                   section is ("Panoramica" or "Materie" or "Voti" or "Pagella") &&
                   (previous.savedAt!=session.Book.savedAt || previous.grades.Count!=session.Book.grades.Count))
                    Render();
            }
            catch(HttpRequestException) { }
            catch(TaskCanceledException) { }
            catch(InvalidDataException) { }
            catch(JsonException) { }
            finally { refreshing=false; }
        };
        sync.Start();
        Closed+=(_,_)=>sync.Stop();
        LoadAppearance();
        Render();
    }

    private async void StartSession(object sender,RoutedEventArgs args)
    {
        layout.Loaded-=StartSession;
        try { await OpenSession(); }
        catch
        {
            message="Impossibile aprire la schermata di accesso. Usa Accedi per riprovare.";
            Render();
        }
    }

    private void HideDemo()
    {
        showDemo = false;
        try { Directory.CreateDirectory(profile); File.WriteAllText(System.IO.Path.Combine(profile, "demo-chiusa"), "1"); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void Render()
    {
        ApplyAppearance();
        layout.Children.Clear();
        layout.ColumnDefinitions.Clear();
        layout.ColumnDefinitions.Add(new() { Width = new(190) });
        layout.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        var rail = Column(8);
        rail.Padding = new(14,28,14,12);
        rail.Background = Brush(12,36,62);
        var brand = Text("Registro Voti",22);
        brand.Foreground = Brush(255,255,255);
        brand.Margin = new(8,0,0,20);
        rail.Children.Add(brand);
        foreach (var item in Sections)
        {
            var nav = Button(item);
            nav.Padding = new(14,12,14,12);
            nav.HorizontalAlignment = HorizontalAlignment.Stretch;
            nav.HorizontalContentAlignment = HorizontalAlignment.Left;
            nav.CornerRadius = new(12);
            nav.Background = item == section ? Brush(228,237,242) : Brush(39,65,89);
            nav.Foreground = item == section ? Brush(8,32,62) : Brush(255,255,255);
            nav.Click += (_, _) => { section = item; Render(); };
            rail.Children.Add(nav);
        }
        layout.Children.Add(rail);
        var page = Column(16);
        page.Margin = new(30,22,30,30);
        var scroller = new ScrollViewer { Content = page };
        Grid.SetColumn(scroller,1);
        layout.Children.Add(scroller);

        var header = new Grid();
        header.ColumnDefinitions.Add(new() { Width = new(1,GridUnitType.Star) });
        header.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var brandBlock = Column(4);
        var title = Text("Registro Voti",29);
        title.FontWeight = Microsoft.UI.Text.FontWeights.Bold;
        title.Foreground = Brush(255,255,255);
        brandBlock.Children.Add(title);
        int schoolYear = DateTime.Today.Month >= 9 ? DateTime.Today.Year : DateTime.Today.Year-1;
        var year = Text($"Anno scolastico {schoolYear}/{(schoolYear+1)%100:00}",14);
        year.Foreground = Brush(255,255,255);
        brandBlock.Children.Add(year);
        header.Children.Add(brandBlock);
        var actions = Row();
        var access = Button(account == null ? "Accedi" : "Esci");
        access.IsEnabled = !busy;
        access.Click += async (_, _) =>
        {
            if (account != null) { if(!ForgetSession()) { Render(); return; } account = null; message = ""; Render(); await Login(); }
            else await Login();
        };
        actions.Children.Add(access);
        var add = Button("+ Nuovo voto");
        add.IsEnabled = Editable;
        add.Click += async (_, _) => await NewGrade();
        actions.Children.Add(add);
        Grid.SetColumn(actions,1);
        header.Children.Add(actions);
        page.Children.Add(header);
        var connection = Text(account == null ? "Modalità ospite · Registro locale" : $"{account.Email} · Registro online",14);
        connection.Foreground = Brush(255,255,255);
        page.Children.Add(connection);
        if (section is "Panoramica" or "Materie" or "Voti")
        {
            var periods = Row();
            foreach (var (label,index) in new[]{"Anno","1° quadr.","2° quadr."}.Select((x,i)=>(x,i)))
            {
                var choice = Button(label);
                if (index == period) { choice.Background = Brush(12,36,62); choice.Foreground = Brush(255,255,255); }
                choice.Click += (_, _) => { period = index; Render(); };
                periods.Children.Add(choice);
            }
            page.Children.Add(periods);
        }
        if (showDemo && account == null && section != "Impostazioni")
        {
            var banner = Row();
            banner.Children.Add(Text("Dati di esempio · Spariscono quando inserisci il primo voto.",15));
            var start = Button("Inizia con i miei voti");
            start.Click += (_, _) => { HideDemo(); Render(); };
            banner.Children.Add(start);
            page.Children.Add(Card(banner));
        }
        if (message.Length > 0) { var info = Column(); info.Children.Add(Text(message,15)); page.Children.Add(Card(info)); }
        var book = ActiveBook;
        var filtered = book with { grades = book.grades.Where(g => period == 0 || (period == 1) == FirstTerm(g,book)).ToList() };
        switch (section)
        {
            case "Panoramica": Dashboard(page,filtered); break;
            case "Materie": page.Children.Add(Card(Subjects(filtered))); break;
            case "Voti": ShowGrades(page,filtered); break;
            case "Pagella": page.Children.Add(Card(Report(book))); break;
            case "Simulatore": page.Children.Add(Card(Simulator(book))); break;
            case "Impostazioni": page.Children.Add(Card(Preferences())); break;
        }
    }

    private static bool FirstTerm(Grade grade, Book book) => string.CompareOrdinal(grade.date,book.settings.cutoff) <= 0;
    private static string Average(Book book)
    {
        var average = Core.Average(book);
        return double.IsFinite(average) ? average.ToString("0.00",System.Globalization.CultureInfo.GetCultureInfo("it-IT")) : "—";
    }

    private void Dashboard(StackPanel page, Book book)
    {
        var cards = new Grid { ColumnSpacing = 16, RowSpacing = 16 };
        cards.ColumnDefinitions.Add(new() { Width = new(2,GridUnitType.Star) });
        cards.ColumnDefinitions.Add(new() { Width = new(3,GridUnitType.Star) });
        cards.RowDefinitions.Add(new() { Height = GridLength.Auto });
        cards.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var summary = Column();
        summary.Children.Add(Text("MEDIA GENERALE",15));
        var dial = new Canvas { Width=260, Height=130 };
        var average = Core.Average(book);
        for(int tick=0; tick<10; tick++)
        {
            double angle=(180-20*tick)*Math.PI/180;
            var block=new Rectangle
            {
                Width=30, Height=20, RadiusX=5, RadiusY=5,
                Fill=tick+1<=Math.Round(average) ? Brush(54,88,110) : Brush(220,230,236),
                RenderTransformOrigin=new(0.5,0.5),
                RenderTransform=new RotateTransform { Angle=-angle*180/Math.PI }
            };
            Canvas.SetLeft(block,115+105*Math.Cos(angle));
            Canvas.SetTop(block,109-105*Math.Sin(angle));
            dial.Children.Add(block);
        }
        summary.Children.Add(new Viewbox { Child=dial, StretchDirection=StretchDirection.DownOnly });
        var number = Text(Average(book),58);
        number.HorizontalAlignment = HorizontalAlignment.Center;
        number.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        summary.Children.Add(number);
        summary.Children.Add(Text($"{book.grades.Count} voti · {book.grades.Select(g=>g.subject).Distinct().Count()} materie",15));
        var add = Button("+ Aggiungi voto");
        add.HorizontalAlignment = HorizontalAlignment.Stretch;
        add.IsEnabled = Editable;
        add.Click += async (_, _) => await NewGrade();
        summary.Children.Add(add);
        var trend = Column();
        trend.Children.Add(Text("Andamento della media",19));
        trend.Children.Add(Trend(book));
        var recent = Grades(book.grades.OrderByDescending(g=>g.date).ThenByDescending(g=>g.ts).Take(5),"Ultimi voti inseriti");
        foreach(var (panel,col,row) in new[]{(summary,0,0),(trend,1,0),(recent,0,1),(Subjects(book),1,1)})
        {
            var card = Card(panel);
            Grid.SetColumn(card,col);
            Grid.SetRow(card,row);
            cards.Children.Add(card);
        }
        page.Children.Add(cards);
    }

    private static StackPanel Trend(Book book)
    {
        var canvas = new Canvas { Width = 490, Height = 206 };
        for (int grade=2; grade<=10; grade+=2)
        {
            double y = 8+(10-grade)*22;
            canvas.Children.Add(new Line { X1=28, X2=484, Y1=y, Y2=y, Stroke=Brush(193,208,217), StrokeThickness=1 });
            var text = Text(grade.ToString(),11);
            Canvas.SetTop(text,y-7);
            canvas.Children.Add(text);
        }
        var days = book.grades.Select(g=>g.date).Distinct().Order().ToArray();
        var line = new Polyline { Stroke=dark?Brush(165,198,217):Brush(54,88,110), StrokeThickness=3 };
        var caption=Text("",14);
        var plot=Column(5);
        for (int i=0; i<days.Length; ++i)
        {
            var part = book with { grades = book.grades.Where(g=>string.CompareOrdinal(g.date,days[i])<=0).ToList() };
            double x = 32+448.0*i/Math.Max(days.Length-1,1);
            double y = 8+(10-Core.Average(part))*22;
            line.Points.Add(new(x,y));
            if (i==days.Length-1)
            {
                var dot = new Ellipse { Width=8, Height=8, Fill=Brush(54,88,110) };
                Canvas.SetLeft(dot,x-4);
                Canvas.SetTop(dot,y-4);
                canvas.Children.Add(dot);
            }
        }
        canvas.Children.Add(line);
        if(days.Length == 0) { var label=Text("Nessun voto nel periodo",16); Canvas.SetLeft(label,140); Canvas.SetTop(label,85); canvas.Children.Add(label); }
        if(days.Length>0)
        {
            canvas.Background=Brush(dark?(byte)24:(byte)242,dark?(byte)45:(byte)246,dark?(byte)65:(byte)248);
            canvas.Tapped+=(_,e)=>{
                int index=Math.Clamp((int)Math.Round((e.GetPosition(canvas).X-32)*Math.Max(days.Length-1,1)/448),0,days.Length-1);
                string day=days[index];
                var entries=book.grades.Where(g=>string.CompareOrdinal(g.date,day)<=0).ToList();
                caption.Text=$"{day} · Media {Average(book with {grades=entries})}";
            };
        }
        plot.Children.Add(new Viewbox { Child=canvas, Stretch=Stretch.Uniform, StretchDirection=StretchDirection.DownOnly });
        plot.Children.Add(caption);
        return plot;
    }
    private ContentDialog Dialog(string title,object content)
    {
        var dialog=new ContentDialog { Title=title, Content=content, XamlRoot=layout.XamlRoot,
            RequestedTheme=layout.RequestedTheme, CloseButtonText="Chiudi" };
        dialog.Opened+=(_,_)=>openDialogs++;
        dialog.Closed+=(_,_)=>openDialogs--;
        return dialog;
    }

    private async Task Import(bool fromClipboard)
    {
        if(!Editable)return;
        busy=true; Render();
        try
        {
            List<Draft> rows;
            using(var input=await Screenshots.OpenAsync(fromClipboard,WinRT.Interop.WindowNative.GetWindowHandle(this)))
            {
                if(input==null)return;
                message="Lettura dello screenshot…"; Render();
                rows=await Screenshots.ReadAsync(input);
            }
            if(rows.Count>500)throw new InvalidDataException("Troppe righe. Ritaglia lo screenshot.");
            List<Grade> seen=ActiveBook.grades.Where(g=>!ActiveBook.demo || !g.demo).ToList();
            rows=rows.Where(row=>{
                var parsed=Core.Parse(row);
                if(parsed==null)return true;
                if(seen.Any(g=>Core.Same(g,parsed)))return false;
                seen.Add(parsed);return true;
            }).ToList();
            if(rows.Count==0){await Empty();return;}
            var panel=new StackPanel{Spacing=12};
            var read=new List<Func<Draft?>>();
            foreach(var row in rows)
            {
                var box=new StackPanel{Spacing=4};
                var include=new CheckBox{Content="Importa riga",IsChecked=true};
                var subject=new TextBox{Header="Materia",Text=row.subject,MaxLength=40};
                var score=new TextBox{Header="Voto",Text=row.label,MaxLength=8};
                var date=new TextBox{Header="Data (AAAA-MM-GG)",Text=row.date,MaxLength=10};
                var type=new ComboBox{Header="Tipo di prova",ItemsSource=Core.Types,SelectedItem=row.kind};
                foreach(var field in new UIElement[]{include,subject,score,date,type})box.Children.Add(field);
                panel.Children.Add(box);
                read.Add(()=>include.IsChecked==true?new(subject.Text,score.Text,date.Text,(string)type.SelectedItem):null);
            }
            var error=Text("",15);
            var review=new StackPanel{Spacing=8,Children={error,new ScrollViewer{MaxHeight=350,Content=panel}}};
            var dialog=Dialog("Controlla i voti",review);
            dialog.PrimaryButtonText="Conferma importazione";
            int count=-1;
            dialog.PrimaryButtonClick+=async (_,eventArgs)=>{
                var selected=read.Select(get=>get()).OfType<Draft>().Select(Core.Parse).ToList();
                if(selected.Count==0 || selected.Any(g=>g==null))
                {error.Text="Seleziona almeno una riga e controlla materia, voto e data.";eventArgs.Cancel=true;return;}
                var deferral=eventArgs.GetDeferral();
                try
                {
                    await ChangeBook(book=>{
                        var result=Register.AddTo(book,selected.OfType<Grade>());
                        count=result.Count;
                        return result.Book;
                    });
                    if(count>0 && account==null) HideDemo();
                }
                catch(Exception ex){error.Text=ex is InvalidDataException?ex.Message:"Salvataggio non riuscito.";eventArgs.Cancel=true;} finally {deferral.Complete();}
            };
            await dialog.ShowAsync();
            if(count==0)await Empty();
            else message=count>0?$"Voti importati: {count}.":"Importazione annullata.";
        }
        catch(InvalidDataException ex){message=ex.Message;}
        catch {message="Impossibile leggere l’immagine. Prova uno screenshot PNG ritagliato o ripeti l’incolla.";}
        finally {busy=false;Render();}
    }
    private async Task Empty()
    {
        message="Nessun nuovo voto.";
        await Dialog("Nessun nuovo voto","Non sono stati trovati voti nuovi. Puoi provare un altro ritaglio.").ShowAsync();
    }
}
