using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;


namespace RegistroVoti;

internal sealed partial class FirebaseAccount
{
    internal bool Google { get; private set; }

    internal static async Task<FirebaseAccount> SignInGoogle()
    {
        _ = FirebaseConfig.ApiKey;
        var configuration=Path.Combine(AppContext.BaseDirectory,"google-desktop.json");
        if(!File.Exists(configuration))
            throw new InvalidOperationException("L’accesso Google richiede il client OAuth Desktop del progetto Firebase.");
        using var settings=JsonDocument.Parse(await File.ReadAllTextAsync(configuration));
        var installed=settings.RootElement.GetProperty("installed");
        string client=installed.GetProperty("client_id").GetString()!;
        string secret=installed.GetProperty("client_secret").GetString()!;
        var probe=new TcpListener(IPAddress.Loopback,0);
        probe.Start();
        int port=((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        string redirect=$"http://127.0.0.1:{port}/";
        using var callback=new HttpListener();
        callback.Prefixes.Add(redirect);
        callback.Start();
        using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(2));
        string verifier=Base64Url(RandomNumberGenerator.GetBytes(32));
        string state=Base64Url(RandomNumberGenerator.GetBytes(32));
        string challenge=Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        string query=await Form(new() {
            ["client_id"]=client,["redirect_uri"]=redirect,["response_type"]="code",
            ["scope"]="openid email profile",["state"]=state,["code_challenge"]=challenge,
            ["code_challenge_method"]="S256",["prompt"]="select_account"
        });
        using var browser=Process.Start(new ProcessStartInfo("https://accounts.google.com/o/oauth2/v2/auth?"+query) { UseShellExecute=true });
        string code;
        while(true)
        {
            var request=await callback.GetContextAsync().WaitAsync(timeout.Token);
            string? receivedState=request.Request.QueryString["state"];
            string? receivedCode=request.Request.QueryString["code"];
            bool matches=receivedState!=null && CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(receivedState),Encoding.ASCII.GetBytes(state));
            var reply=Encoding.UTF8.GetBytes(matches?"Puoi chiudere questa scheda e tornare a Registro Voti.":"Richiesta non riconosciuta.");
            request.Response.ContentType="text/plain; charset=utf-8";
            request.Response.StatusCode=matches?200:400;
            await request.Response.OutputStream.WriteAsync(reply,timeout.Token);
            request.Response.Close();
            if(!matches) continue;
            code=receivedCode??throw new InvalidOperationException("Accesso Google annullato.");
            break;
        }
        using var exchange=await Http.PostAsync("https://oauth2.googleapis.com/token",new FormUrlEncodedContent(new Dictionary<string,string>{
            ["client_id"]=client,["client_secret"]=secret,["redirect_uri"]=redirect,["grant_type"]="authorization_code",
            ["code"]=code,["code_verifier"]=verifier
        }),timeout.Token);
        if(!exchange.IsSuccessStatusCode) throw new InvalidOperationException("Google non ha completato l’accesso.");
        using var google=JsonDocument.Parse(await exchange.Content.ReadAsStringAsync());
        string idToken=google.RootElement.GetProperty("id_token").GetString()!;
        string credential=await Form(new() { ["id_token"]=idToken,["providerId"]="google.com" });
        using var response=await Request("signInWithIdp",new {postBody=credential,requestUri="http://localhost",returnSecureToken=true});
        if(!response.IsSuccessStatusCode)
        {
            using var failure=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var message=failure.RootElement.GetProperty("error").GetProperty("message").GetString();
            var errorCode=message?.Split(':', ' ')[0];
            const string prefix="Firebase ha rifiutato l’accesso Google";
            throw new InvalidOperationException(errorCode switch
            {
                "INVALID_IDP_RESPONSE" or "INVALID_CREDENTIAL" => prefix + ". Verifica che il client OAuth Desktop sia autorizzato dal provider Google in Firebase.",
                "OPERATION_NOT_ALLOWED" => prefix + ". Abilita il provider Google in Firebase Authentication.",
                "API_KEY_INVALID" => prefix + ". Controlla la chiave API Firebase.",
                _ => prefix + $" (HTTP {(int)response.StatusCode})."
            });
        }
        using var identity=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var result=new FirebaseAccount(identity.RootElement.GetProperty("email").GetString()!,identity.RootElement) { Google=true };
        await result.Reload();
        return result;
    }

    private static string Base64Url(byte[] input) => Convert.ToBase64String(input).TrimEnd('=').Replace('+','-').Replace('/','_');
    private static async Task<string> Form(Dictionary<string,string> values)
    {
        using var content=new FormUrlEncodedContent(values);
        return await content.ReadAsStringAsync();
    }
}
