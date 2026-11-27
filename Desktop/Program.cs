using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Dispatching;

namespace RegistroVoti;
internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();
        if(args is ["--verify",var image,var directory])
        {
            Verification.Run(image,directory).GetAwaiter().GetResult();
            return;
        }
        string? profile=args is ["--verify-ui",var path] && Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any()
            ?Path.GetFullPath(path):null;
        if(args.Length>0 && profile==null) return;
        using var instance=new Mutex(true,profile==null?@"Local\RegistroVoti.Desktop.0_1":null,out var first);
        if(!first) return;
        Application.Start(parameters=>{
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new DesktopApp(profile);
        });
    }
}
public sealed partial class DesktopApp:Application
{
    private RegisterWindow? window;
    private readonly string? testProfile;
    internal DesktopApp(string? testProfile) {this.testProfile=testProfile; InitializeComponent();}
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        window=new RegisterWindow(testProfile);
        window.Activate();
    }
}
