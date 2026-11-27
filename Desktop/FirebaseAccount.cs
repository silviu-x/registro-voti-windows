using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RegistroVoti;

internal sealed partial class FirebaseAccount
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    internal static async Task<FirebaseAccount> SignIn(string email,string password)
    {
        var account=await Authenticate("signInWithPassword",email,password);
        await account.Reload();
        return account;
    }

    internal static Task<FirebaseAccount> SignUp(string email,string password) => Authenticate("signUp",email,password);

    private static async Task<FirebaseAccount> Authenticate(string method,string email,string password)
    {
        using var auth=await Request(method,new {email,password,returnSecureToken=true});
        if(!auth.IsSuccessStatusCode)
            throw new InvalidOperationException(method=="signUp"
                ?"Registrazione non riuscita. Verifica i dati e usa una password di almeno sei caratteri."
                :"Accesso non riuscito. Controlla email e password.");
        using var identity=JsonDocument.Parse(await auth.Content.ReadAsStringAsync());
        return new FirebaseAccount(email,identity.RootElement);
    }

    internal static async Task Reset(string email)
    {
        using var response = await Request("sendOobCode", new { requestType = "PASSWORD_RESET", email });
        if (response.IsSuccessStatusCode) return;
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        if (body.RootElement.GetProperty("error").GetProperty("message").GetString() != "EMAIL_NOT_FOUND")
            throw new InvalidOperationException("Recupero password non riuscito. Riprova più tardi.");
    }

    private static Task<HttpResponseMessage> Request(string action, object data) =>
        Http.PostAsJsonAsync($"https://identitytoolkit.googleapis.com/v1/accounts:{action}?key={FirebaseConfig.ApiKey}", data);

    private static JsonObject DecodeFields(JsonElement fields) =>
        new(fields.EnumerateObject().Select(field => KeyValuePair.Create(field.Name, Decode(field.Value))));

    private static JsonNode? Decode(JsonElement field)
    {
        var value = field.EnumerateObject().First();
        return value.Name switch
        {
            "stringValue" => JsonValue.Create(value.Value.GetString()),
            "integerValue" => JsonValue.Create(long.Parse(value.Value.GetString()!, System.Globalization.CultureInfo.InvariantCulture)),
            "doubleValue" => JsonValue.Create(value.Value.GetDouble()),
            "booleanValue" => JsonValue.Create(value.Value.GetBoolean()),
            "mapValue" => value.Value.TryGetProperty("fields", out var fields) ? DecodeFields(fields) : new JsonObject(),
            "arrayValue" => value.Value.TryGetProperty("values", out var items)
                ? new JsonArray(items.EnumerateArray().Select(Decode).ToArray()) : new JsonArray(),
            _ => null
        };
    }
}
