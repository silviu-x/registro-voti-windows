# Registro Voti Windows

App nativa portatile per Windows x64 con WinUI 3, logica Rust e OCR Tesseract. Il progetto è in sviluppo. Dopo la compilazione avvia `artifacts/win-x64/RegistroVoti.exe` dalla cartella che contiene anche le dipendenze.

In Voti puoi filtrare per materia e tipo, inserire, modificare, eliminare e importare da screenshot. Scegli un file, usa «Incolla immagine» oppure Ctrl+V. L’anteprima consente di correggere le date, escludere righe e confermare. In Impostazioni trovi tema, gradiente, testo, preferenze scolastiche, backup e gestione dei dati.

La presa visione della privacy precede il primo accesso. Sono disponibili modalità ospite, registrazione, accesso e recupero password via email. Il registro è aggiornato periodicamente da Firebase. Le scritture verificano la versione del documento cloud e riprovano sullo stato recente in caso di concorrenza. Il token di rinnovo della sessione è protetto nel profilo Windows e viene rimosso con «Esci».

## Accesso Google

Crea nello stesso progetto un client OAuth di tipo «Applicazione desktop» e autorizzalo per il provider Google in Firebase Authentication. Dopo la compilazione, salva la chiave API del progetto in firebase-api-key.txt accanto a RegistroVoti.exe. Il file serve anche per accedere con email e password. Lo ZIP pubblico include la modalità ospite. Per usare il cloud, aggiungi la configurazione Firebase locale. Salva il JSON scaricato come `Desktop/google-desktop.json` in locale e ricompila. L’app usa il browser di sistema e attende il ritorno su loopback. [OAuth desktop Google](https://developers.google.com/identity/protocols/oauth2/native-app) · [Firebase Auth REST](https://firebase.google.com/docs/reference/rest/auth)

## Compilazione e collaudo

Esegui `./build.ps1 -Verify` da PowerShell con SDK .NET compatibile con net8.0-windows e Rust stabile x64 con il relativo linker. Il modello italiano di Tesseract e i glifi del registro sono inclusi in assets/ocr/. Lo script pubblica la cartella portatile e verifica calcoli, OCR, appunti sintetici, duplicati, salvataggio e ripristino JSON. Navigazione, privacy al primo accesso, inserimento, modifica ed eliminazione sono stati provati nella finestra con un profilo temporaneo.

Restano il collaudo con due account Firebase, Google con il client desktop del progetto, le scritture simultanee reali, il rinnovo della sessione con un account e il collaudo su un PC pulito.

[Informativa Windows](Desktop/Privacy.txt) · [Licenza del modello OCR](assets/ocr/Tesseract-Model-LICENSE.txt)
