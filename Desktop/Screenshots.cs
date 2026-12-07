using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics.Imaging;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;
using Tesseract;

namespace RegistroVoti;
internal static class Screenshots
{
    internal static async Task<IRandomAccessStream?> OpenAsync(bool paste, IntPtr hwnd)
    {
        if(paste)
        {
            return await ImageFromClipboardAsync(Clipboard.GetContent());
        }
        var picker=new FileOpenPicker();
        WinRT.Interop.InitializeWithWindow.Initialize(picker,hwnd);
        foreach(var ext in new[]{".png",".jpg",".jpeg",".bmp"}) picker.FileTypeFilter.Add(ext);
        var file=await picker.PickSingleFileAsync();
        return file==null?null:await file.OpenReadAsync();
    }
    internal static async Task<IRandomAccessStream> ImageFromClipboardAsync(DataPackageView data)
    {
            if(data.Contains(StandardDataFormats.Bitmap))
                return await (await data.GetBitmapAsync()).OpenReadAsync();
            if(data.Contains("PNG") && await data.GetDataAsync("PNG") is IRandomAccessStream png) return png;
            throw new InvalidDataException("Gli appunti non contengono un’immagine. Copia uno screenshot e riprova.");
    }
    internal static async Task<List<Draft>> ReadAsync(IRandomAccessStream input)
    {
        if(input.Size==0) throw new InvalidDataException("L’immagine è vuota.");
        if(input.Size>64UL*1024*1024) throw new InvalidDataException("Lo screenshot supera 64 MiB. Ritaglialo e riprova.");
        var decoder=await BitmapDecoder.CreateAsync(input);
        if((ulong)decoder.PixelWidth*decoder.PixelHeight>16000000)
            throw new InvalidDataException("Ritaglia l’immagine a meno di 16 megapixel.");
        using var bitmap=await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Ignore);
        int width=bitmap.PixelWidth, height=bitmap.PixelHeight;
        var rgb=new Windows.Storage.Streams.Buffer((uint)(width*height*4));
        bitmap.CopyToBuffer(rgb);
        Windows.Security.Cryptography.CryptographicBuffer.CopyToByteArray(rgb,out byte[] bytes);
        int[] pixels=new int[width*height];
        System.Buffer.BlockCopy(bytes,0,pixels,0,bytes.Length);
        using var encoded=new InMemoryRandomAccessStream();
        var encoder=await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId,encoded);
        encoder.SetSoftwareBitmap(bitmap);
        await encoder.FlushAsync();
        encoded.Seek(0);
        using var stream=encoded.AsStreamForRead();
        using var buffer=new MemoryStream();
        await stream.CopyToAsync(buffer);
        return await Task.Run(()=>{
            using var engine=new TesseractEngine(Path.Combine(AppContext.BaseDirectory,"tessdata"),"ita",EngineMode.LstmOnly);
            using var image=Pix.LoadFromMemory(buffer.ToArray());
            var structured=BadgeLayout.Read(engine,image,pixels,width,height);
            if(structured.Count>0) return structured;
            using var page=engine.Process(image,PageSegMode.SingleBlock);
            return Core.Rows(page.GetText());
        });
    }
}
