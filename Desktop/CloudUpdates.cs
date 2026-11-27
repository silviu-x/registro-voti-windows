using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RegistroVoti;

internal sealed partial class FirebaseAccount
{
    private readonly SemaphoreSlim gate=new(1);
    private string token;
    private string refresh;
    private readonly string uid;
    private DateTimeOffset expires;
    internal string Email { get; }
    internal Book Book { get; private set; } = Book.Empty();

    private FirebaseAccount(string email, JsonElement auth)
    {
        Email=email;
        uid=auth.GetProperty("localId").GetString()!;
        token=auth.GetProperty("idToken").GetString()!;
        refresh=auth.GetProperty("refreshToken").GetString()!;
        expires=DateTimeOffset.UtcNow.AddSeconds(3300);
    }

    private string DocumentUrl =>
        $"https://firestore.googleapis.com/v1/projects/{FirebaseConfig.Project}/databases/(default)/documents/users/{Uri.EscapeDataString(uid)}";

    private async Task<string> Token()
    {
        if(DateTimeOffset.UtcNow<expires) return token;
        using var response=await Http.PostAsync($"https://securetoken.googleapis.com/v1/token?key={FirebaseConfig.ApiKey}",
            new FormUrlEncodedContent(new Dictionary<string,string>{{"grant_type","refresh_token"},{"refresh_token",refresh}}));
        response.EnsureSuccessStatusCode();
        using var auth=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        token=auth.RootElement.GetProperty("id_token").GetString()!;
        refresh=auth.RootElement.GetProperty("refresh_token").GetString()!;
        expires=DateTimeOffset.UtcNow.AddSeconds(3300);
        return token;
    }

    private async Task<HttpResponseMessage> Firestore(HttpMethod method,string suffix="",object? data=null)
    {
        using var request=new HttpRequestMessage(method,DocumentUrl+suffix);
        request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",await Token());
        if(data!=null) request.Content=JsonContent.Create(data);
        return await Http.SendAsync(request);
    }

    private async Task<(Book Book,string? Version)> ReadCloud()
    {
        using var response=await Firestore(HttpMethod.Get);
        if(response.StatusCode==HttpStatusCode.NotFound) return (Book.Empty(),null);
        response.EnsureSuccessStatusCode();
        using var document=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var fields=DecodeFields(document.RootElement.GetProperty("fields"));
        return (Register.Read(fields.ToJsonString()),document.RootElement.GetProperty("updateTime").GetString());
    }

    internal async Task Reload()
    {
        await gate.WaitAsync();
        try { Book=(await ReadCloud()).Book; }
        finally { gate.Release(); }
    }
    internal async Task Change(Func<Book,Book> update)
    {
        await gate.WaitAsync();
        try { await WriteCloud(update); }
        finally { gate.Release(); }
    }

    private async Task WriteCloud(Func<Book,Book> update)
    {
        for(int attempt=0;attempt<4;attempt++)
        {
            var (current,version)=await ReadCloud();
            var next=update(current);
            if(ReferenceEquals(next,current)) { Book=current; return; }
            next=next with { savedAt=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
            Register.Validate(next);
            string condition=version==null?"?currentDocument.exists=false":"?currentDocument.updateTime="+Uri.EscapeDataString(version);
            using var response=await Firestore(HttpMethod.Patch,condition,new {fields=EncodeObject(JsonSerializer.SerializeToElement(next))});
            if(response.IsSuccessStatusCode) { Book=next; return; }
            using var error=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            string? status=error.RootElement.GetProperty("error").GetProperty("status").GetString();
            if(status is not ("FAILED_PRECONDITION" or "ALREADY_EXISTS" or "ABORTED")) response.EnsureSuccessStatusCode();
        }
        throw new InvalidOperationException("Il registro è stato modificato su un altro dispositivo. Riprova.");
    }

    internal async Task Delete(string password)
    {
        var verified=Google?await SignInGoogle():await Authenticate("signInWithPassword",Email,password);
        if(verified.uid!=uid) throw new InvalidOperationException("L’account non corrisponde.");
        using var data=await verified.Firestore(HttpMethod.Delete);
        if(data.StatusCode!=HttpStatusCode.NotFound) data.EnsureSuccessStatusCode();
        using var response=await Request("delete",new {idToken=verified.token});
        if(!response.IsSuccessStatusCode)
            throw new InvalidOperationException("Il registro cloud è stato eliminato. Riprova per completare la cancellazione dell’account.");
    }

    private static Dictionary<string,object> EncodeObject(JsonElement fields) =>
        fields.EnumerateObject().ToDictionary(property=>property.Name,property=>Encode(property.Value));
    private static object Encode(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => new { mapValue=new { fields=EncodeObject(value) } },
        JsonValueKind.Array => new { arrayValue=new { values=value.EnumerateArray().Select(Encode).ToArray() } },
        JsonValueKind.String => new { stringValue=value.GetString() },
        JsonValueKind.Number when value.TryGetInt64(out long n) => new { integerValue=n.ToString(System.Globalization.CultureInfo.InvariantCulture) },
        JsonValueKind.Number => new { doubleValue=value.GetDouble() },
        JsonValueKind.True or JsonValueKind.False => new { booleanValue=value.GetBoolean() },
        _ => new { nullValue=(object?)null }
    };
}
