param([switch]$Verify)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    cargo test --locked --manifest-path core/Cargo.toml
    if ($LASTEXITCODE) { throw 'Test Rust falliti.' }
    cargo build --release --locked --manifest-path core/Cargo.toml
    if ($LASTEXITCODE) { throw 'Compilazione Rust fallita.' }
    Copy-Item core/target/release/registro_core.dll Desktop/registro_core.dll -Force
    $source = [IO.File]::OpenRead((Resolve-Path 'assets/ocr/ita.traineddata.gz'))
    try {
        $folder = New-Item -Force -ItemType Directory Desktop/tessdata
        $model = [IO.File]::Create((Join-Path $folder.FullName 'ita.traineddata'))
        $gzip = [IO.Compression.GzipStream]::new($source,[IO.Compression.CompressionMode]::Decompress)
        try { $gzip.CopyTo($model) } finally { $model.Dispose(); $gzip.Dispose() }
    } finally { $source.Dispose() }
    dotnet publish Desktop/RegistroVoti.csproj -c Release --self-contained true -o artifacts/win-x64
    if ($LASTEXITCODE) { throw 'Pubblicazione Windows fallita.' }
    if ($Verify) {
        Add-Type -AssemblyName System.Drawing
        $testDir = Join-Path ([IO.Path]::GetTempPath()) ('registro-verifica-'+[guid]::NewGuid())
        $data = New-Item -ItemType Directory (Join-Path $testDir 'data') -Force
        $sample = Join-Path $testDir 'campione.png'
        $bitmap = [Drawing.Bitmap]::new(1100,150)
        $graphics = [Drawing.Graphics]::FromImage($bitmap)
        $font = [Drawing.Font]::new('Arial',38)
        try {
            $graphics.Clear([Drawing.Color]::White)
            $graphics.DrawString('Matematica 7 Orale 04/11/2026',$font,[Drawing.Brushes]::Black,15,30)
            $bitmap.Save($sample,[Drawing.Imaging.ImageFormat]::Png)
        } finally { $font.Dispose(); $graphics.Dispose(); $bitmap.Dispose() }
        $arguments = '--verify "{0}" "{1}"' -f $sample,$data.FullName
        $process = Start-Process artifacts/win-x64/RegistroVoti.exe -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
        if ($process.ExitCode) { throw "Verifica integrata fallita ($($process.ExitCode))." }
        Write-Output 'OCR italiano, immagine appunti, revisione dati, persistenza e duplicati verificati.'
    }
} finally { Pop-Location }
