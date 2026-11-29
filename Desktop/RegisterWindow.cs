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
    private readonly Border titleStrip = new() { Height = 32, Padding = new(12, 0, 0, 0) };
    private Action<double>? resizePage;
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
    private static StackPanel Column(double spacing = 12) => new() { Spacing = spacing };
    private static StackPanel Row() => new() { Orientation = Orientation.Horizontal, Spacing = 8 };
    private Book ActiveBook => account?.Book ?? (showDemo ? examples : register?.Book ?? Book.Empty());
    private bool Editable => (register != null || account != null) && !busy;

    internal RegisterWindow(string? testProfile = null)
    {
        if (testProfile != null) profile = testProfile;
        Title = "Registro Voti";
        AppWindow.Resize(new(1180, 820));
        layout.Loaded+=StartSession;
        layout.SizeChanged += (_, args) => resizePage?.Invoke(args.NewSize.Width);
        var frame = new Grid();
        frame.RowDefinitions.Add(new() { Height = GridLength.Auto });
        frame.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
        frame.Children.Add(titleStrip);
        Grid.SetRow(layout, 1);
        frame.Children.Add(layout);
        Content = frame;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(titleStrip);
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
                if(ReferenceEquals(account,session) && !busy && !loginOpen && openDialogs==0 &&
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
        ApplyAppearance();
    }

    private async void StartSession(object sender,RoutedEventArgs args)
    {
        layout.Loaded-=StartSession;
        try { await OpenSession(); }
        catch
        {
            message="Impossibile aprire la schermata di accesso. Usa Accedi per riprovare.";
            loginOpen=false;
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
        layout.RowDefinitions.Clear();
        layout.ColumnDefinitions.Clear();
        layout.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var railColumn = new ColumnDefinition();
        layout.ColumnDefinitions.Add(railColumn);
        layout.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        var page = Column(10);
        var scroller = new ScrollViewer { Content = page, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        Grid.SetColumn(scroller, 1);
        layout.Children.Add(scroller);
        var navigation = Navigation();
        Grid.SetRow(navigation, 1);
        Grid.SetColumnSpan(navigation, 2);
        layout.Children.Add(navigation);
        var rail = NavigationRail();
        Grid.SetRowSpan(rail, 2);
        layout.Children.Add(rail);
        resizePage = width =>
        {
            bool desktop = width > 900;
            railColumn.Width = new(desktop ? 190 * (1 + .15 * textScale) : 0);
            rail.Visibility = desktop ? Visibility.Visible : Visibility.Collapsed;
            navigation.Visibility = desktop ? Visibility.Collapsed : Visibility.Visible;
            double gutter = desktop ? Math.Clamp(width * .03, 16, 56) : 12;
            page.Margin = new(gutter, desktop ? 16 : 8, gutter, 16);
        };
        resizePage(layout.ActualWidth);

        var header = new Grid();
        header.ColumnDefinitions.Add(new() { Width = new(1,GridUnitType.Star) });
        header.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var brandBlock = Column(4);
        var title = Text(section == "Panoramica" ? "Registro Voti" : section,28);
        title.FontWeight = Microsoft.UI.Text.FontWeights.Bold;
        brandBlock.Children.Add(title);
        int schoolYear = DateTime.Today.Month >= 9 ? DateTime.Today.Year : DateTime.Today.Year-1;
        var year = Text($"Anno scolastico {schoolYear}/{(schoolYear+1)%100:00}",14);
        year.Foreground = SecondaryInk;
        if (section == "Panoramica") brandBlock.Children.Add(year);
        header.Children.Add(brandBlock);
        var actions = Row();
        var add = Button("+ Nuovo voto", primary: true);
        add.IsEnabled = Editable;
        add.Click += async (_, _) => await NewGrade();
        if (section != "Impostazioni") actions.Children.Add(add);
        Grid.SetColumn(actions,1);
        header.Children.Add(actions);
        page.Children.Add(header);
        var connection = Text(account == null ? "Ospite · su questo dispositivo" : "Registro online",12);
        connection.Foreground = SecondaryInk;
        if (section == "Panoramica") page.Children.Add(connection);
        if (section is "Panoramica" or "Materie" or "Voti")
        {
            var periods = new Grid { ColumnSpacing = 3 };
            foreach (var (label,index) in new[]{"Anno","1° quadr.","2° quadr."}.Select((x,i)=>(x,i)))
            {
                periods.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
                var choice = Button(label, primary: index == period);
                choice.MinHeight = 44;
                choice.BorderThickness = new(0);
                choice.HorizontalAlignment = HorizontalAlignment.Stretch;
                choice.Click += (_, _) => { period = index; Render(); };
                Grid.SetColumn(choice, index);
                periods.Children.Add(choice);
            }
            page.Children.Add(new Border
            {
                Background = Variant, CornerRadius = new(14), Padding = new(3), Child = periods,
                HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = 320
            });
        }
        if (showDemo && account == null && section == "Panoramica")
        {
            var banner = Column(8);
            banner.Children.Add(Text("Dati di esempio",15));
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
            case "Impostazioni": ShowPreferences(page); break;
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
        var summary = Column(8);
        var label = Text("MEDIA GENERALE · " + (period == 0 ? "TUTTO L’ANNO" : $"{period}° QUADR."), 12);
        label.Foreground = Accent;
        label.TextAlignment = TextAlignment.Center;
        summary.Children.Add(label);
        var dial = new Canvas { Width=260, Height=130 };
        var average = Core.Average(book);
        for(int tick=0; tick<10; tick++)
        {
            double angle=(185+17*tick)*Math.PI/180;
            double fill=double.IsFinite(average) ? Math.Clamp(average-tick,0,1) : 0;
            var block=new Rectangle
            {
                Width=34, Height=20, RadiusX=5, RadiusY=5,
                Fill=new SolidColorBrush(Mix(Variant.Color,Accent.Color,fill)),
                RenderTransformOrigin=new(0.5,0.5),
                RenderTransform=new RotateTransform { Angle=angle*180/Math.PI }
            };
            Canvas.SetLeft(block,113+103*Math.Cos(angle));
            Canvas.SetTop(block,115+103*Math.Sin(angle));
            dial.Children.Add(block);
        }
        var gauge=new Grid { MaxWidth=330, Height=142, HorizontalAlignment=HorizontalAlignment.Stretch };
        gauge.Children.Add(new Viewbox { Child=dial, Stretch=Stretch.Uniform });
        var number = Text(Average(book),42);
        number.HorizontalAlignment = HorizontalAlignment.Center;
        number.VerticalAlignment = VerticalAlignment.Bottom;
        number.FontWeight = Microsoft.UI.Text.FontWeights.Bold;
        gauge.Children.Add(number);
        summary.Children.Add(gauge);
        var totals = Text($"{book.grades.Count} voti · {book.grades.Select(g=>g.subject).Distinct().Count()} materie", 14);
        totals.TextAlignment = TextAlignment.Center;
        summary.Children.Add(totals);
        if (book.grades.Count > 0 && DateOnly.TryParse(book.grades.Max(g => g.date), out var lastDay))
        {
            string before = lastDay.AddDays(-14).ToString("yyyy-MM-dd");
            var previous = Core.Average(book with { grades = book.grades.Where(g => string.CompareOrdinal(g.date, before) <= 0).ToList() });
            if (double.IsFinite(previous))
            {
                var difference = (average - previous).ToString("+0.00;-0.00;0.00", System.Globalization.CultureInfo.GetCultureInfo("it-IT"));
                var comparison = Text($"{difference} rispetto a due settimane fa", 14);
                comparison.TextAlignment = TextAlignment.Center;
                summary.Children.Add(comparison);
            }
        }
        var add = Button("+ Aggiungi voto", primary: true);
        add.HorizontalAlignment = HorizontalAlignment.Stretch;
        add.IsEnabled = Editable;
        add.Click += async (_, _) => await NewGrade();
        summary.Children.Add(add);
        var trend = Column();
        trend.Children.Add(Text("Andamento della media",19));
        trend.Children.Add(Trend(book));
        var recent = Column(8);
        recent.Children.Add(Text("Ultimi voti inseriti",22));
        var recentScroll = new ScrollViewer
        {
            Content = Grades(book.grades.OrderByDescending(g => g.ts)),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = 180
        };
        recent.Children.Add(recentScroll);
        var cards = new[] { Card(summary), Card(trend), Card(recent), Card(Subjects(book)) };
        cards[2].VerticalAlignment = VerticalAlignment.Top;
        var dashboard = new Grid { ColumnSpacing = 16, RowSpacing = 16 };
        dashboard.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        var secondColumn = new ColumnDefinition { Width = new(0) };
        dashboard.ColumnDefinitions.Add(secondColumn);
        foreach (var card in cards)
        {
            dashboard.RowDefinitions.Add(new() { Height = GridLength.Auto });
            dashboard.Children.Add(card);
            Grid.SetRow(card, dashboard.Children.Count - 1);
        }
        dashboard.SizeChanged += (_, args) =>
        {
            bool columns = layout.ActualWidth > 900 && args.NewSize.Width >= 640;
            dashboard.ColumnDefinitions[0].Width = new(columns ? .85 : 1, GridUnitType.Star);
            secondColumn.Width = columns ? new(1.4, GridUnitType.Star) : new(0);
            for (int index = 0; index < cards.Length; index++)
            {
                Grid.SetColumn(cards[index], columns ? index % 2 : 0);
                Grid.SetRow(cards[index], columns ? index / 2 : index);
                Grid.SetColumnSpan(cards[index], columns ? 1 : 2);
            }
        };
        dashboard.LayoutUpdated += (_, _) =>
        {
            if (!recentScroll.IsLoaded) return;
            double top = recentScroll.TransformToVisual(page).TransformPoint(new(0, 0)).Y;
            double available = layout.RowDefinitions[0].ActualHeight - page.Margin.Top - top - 32;
            double height = Math.Max(180, available);
            if (Math.Abs(height - recentScroll.MaxHeight) > 1) recentScroll.MaxHeight = height;
        };
        page.Children.Add(dashboard);
    }

    private ContentDialog Dialog(string title,object content)
    {
        var dialog=new ContentDialog { Title=title, Content=content, XamlRoot=layout.XamlRoot,
            RequestedTheme=layout.RequestedTheme, CloseButtonText="Chiudi" };
        dialog.Opened+=(_,_)=>openDialogs++;
        dialog.Closed+=(_,_)=>openDialogs--;
        return dialog;
    }

    private async Task<bool> Import(bool fromClipboard)
    {
        if(!Editable)return false;
        busy=true; Render();
        try
        {
            List<Draft> rows;
            using(var input=await Screenshots.OpenAsync(fromClipboard,WinRT.Interop.WindowNative.GetWindowHandle(this)))
            {
                if(input==null)return false;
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
            if(rows.Count==0){await Empty();return false;}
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
            if(await dialog.ShowAsync()!=ContentDialogResult.Primary)
            {
                message="Importazione annullata.";
                return false;
            }
            if(count==0)await Empty();
            else message=$"Voti importati: {count}.";
            return count>0;
        }
        catch(InvalidDataException ex){message=ex.Message;}
        catch {message="Impossibile leggere l’immagine. Prova uno screenshot PNG ritagliato o ripeti l’incolla.";}
        finally {busy=false;Render();}
        return false;
    }
    private async Task Empty()
    {
        message="Nessun nuovo voto.";
        await Dialog("Nessun nuovo voto","Non sono stati trovati voti nuovi. Puoi provare un altro ritaglio.").ShowAsync();
    }
}
