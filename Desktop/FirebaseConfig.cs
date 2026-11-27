namespace RegistroVoti;
internal static class FirebaseConfig
{
    internal const string Project = "registro-voti-67241";

    internal static string ApiKey
    {
        get
        {
            var path = Path.Combine(AppContext.BaseDirectory, "firebase-api-key.txt");
            var key = File.Exists(path) ? File.ReadAllText(path).Trim() : "";
            if (key.Length == 0)
                throw new InvalidOperationException("Per usare l’account, aggiungi firebase-api-key.txt accanto a RegistroVoti.exe.");
            return Uri.EscapeDataString(key);
        }
    }
}
