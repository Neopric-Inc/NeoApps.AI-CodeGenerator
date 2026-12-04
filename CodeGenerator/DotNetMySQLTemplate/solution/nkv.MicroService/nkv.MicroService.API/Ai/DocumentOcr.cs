using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using BitMiracle.LibTiff.Classic;
using SkiaSharp;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Writer;

namespace nkv.MicroService.API.Ai
{
    /// <summary>
    /// Reads scanned PDFs, photos and images with Claude (vision / PDF input) or an OpenAI-compatible vision model. Images are
    /// re-oriented from EXIF, converted (BMP, WebP, TIFF pages) and downscaled to stay within the API limits; long PDFs are sent
    /// to Claude in small page batches. For OpenAI-compatible endpoints each PDF page is rendered to an image (any scanner
    /// encoding: JBIG2, CCITT, JPEG 2000...), and with a size budget (NVIDIA's hosted API takes images up to ~180 KB inline)
    /// pages are sent in grayscale at the best quality that fits.
    /// </summary>
    public sealed class DocumentOcr
    {
        private const int PdfPagesPerCall = 8;
        private const int MaxEdge = 2000;
        private const string Instructions =
            "Transcribe ALL text in this content exactly as written, in reading order. Keep tables as one line per row with ' | ' between cells. " +
            "Keep numbers, dates, amounts and currency symbols exactly. Mark handwriting as [handwritten: ...] and unreadable parts as [illegible]. " +
            "Do not summarise or add commentary. If there is little or no text (a photo of a prototype, a test rig, a chart), write one line starting with " +
            "'[image]' that describes what is shown, then transcribe any visible labels or readings.";

        private readonly ClaudeClient _claude;
        private readonly string _model;
        private readonly CancellationToken _ct;

        private readonly bool _imagesOnly;
        private readonly int _maxImageBytes;
        private const int MaxPdfPages = 300;

        /// <param name="imagesOnly">OpenAI-compatible endpoints can't take PDFs: send each page's scanned image instead.</param>
        /// <param name="maxImageBytes">Largest JPEG the endpoint accepts inline (0 = no limit beyond the 2000 px edge).</param>
        public DocumentOcr(ClaudeClient claude, string model, CancellationToken ct, bool imagesOnly = false, int maxImageBytes = 0)
        {
            _claude = claude;
            _imagesOnly = imagesOnly;
            _maxImageBytes = maxImageBytes;
            _model = model;
            _ct = ct;
        }

        public List<string> Read(byte[] content, string extension) =>
            extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase) ? Pdf(content) : Image(content, extension);

        private List<string> Pdf(byte[] bytes)
        {
            if (_imagesOnly) return PdfAsImages(bytes);
            var pages = new List<string>();
            using var doc = PdfDocument.Open(bytes);
            var count = doc.NumberOfPages;
            for (var start = 1; start <= count; start += PdfPagesPerCall)
            {
                var end = Math.Min(count, start + PdfPagesPerCall - 1);
                var builder = new PdfDocumentBuilder();
                for (var p = start; p <= end; p++) builder.AddPage(doc, p);
                var chunk = builder.Build();
                var text = Ask(new JsonObject
                {
                    ["type"] = "document",
                    ["source"] = new JsonObject { ["type"] = "base64", ["media_type"] = "application/pdf", ["data"] = Convert.ToBase64String(chunk) },
                }, $"This is pages {start}-{end} of a scanned PDF. Start each page with a line '=== PAGE n ===' (n = page number within this excerpt, from 1).");
                var parts = Regex.Split(text, @"^=== PAGE \d+ ===\s*$", RegexOptions.Multiline).Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
                if (parts.Count == 0) parts.Add(text);
                pages.AddRange(parts);
            }
            return pages;
        }

        /// <summary>Renders each PDF page to an image and reads it (works for every scanner encoding). Falls back to the page's
        /// embedded pictures if the PDF can't be rendered.</summary>
        private List<string> PdfAsImages(byte[] bytes)
        {
            int count;
            try { count = PDFtoImage.Conversion.GetPageCount(bytes); }
            catch (Exception) { return PdfEmbeddedImages(bytes); }
            if (count > MaxPdfPages) throw new AiException($"This PDF has {count} pages; scanned PDFs up to {MaxPdfPages} pages can be read. Split it and upload the parts.");
            var pages = new List<string>();
            for (var p = 0; p < count; p++)
            {
                _ct.ThrowIfCancellationRequested();
                using var bmp = PDFtoImage.Conversion.ToImage(bytes, page: p, options: new PDFtoImage.RenderOptions(Dpi: 200, WithAnnotations: true));
                var text = AskImage(Encode(bmp, _maxImageBytes));
                pages.Add(text.Length > 0 ? text : "[illegible]");
            }
            return pages;
        }

        /// <summary>Fallback: the largest pictures embedded in each page (no rendering).</summary>
        private List<string> PdfEmbeddedImages(byte[] bytes)
        {
            var pages = new List<string>();
            using var doc = PdfDocument.Open(bytes);
            foreach (var page in doc.GetPages())
            {
                var text = new List<string>();
                foreach (var img in page.GetImages().OrderByDescending(i => i.WidthInSamples * i.HeightInSamples).Take(3))
                {
                    byte[] jpeg = null;
                    try { jpeg = img.TryGetPng(out var png) ? Jpeg(png) : Jpeg(img.RawBytes.ToArray()); }
                    catch (AiException) { }
                    if (jpeg == null) continue;
                    text.Add(AskImage(jpeg));
                }
                pages.Add(text.Count > 0 ? string.Join("\n", text) : "[illegible]");
            }
            return pages;
        }

        private string AskImage(byte[] jpeg) => Ask(new JsonObject
        {
            ["type"] = "image",
            ["source"] = new JsonObject { ["type"] = "base64", ["media_type"] = "image/jpeg", ["data"] = Convert.ToBase64String(jpeg) },
        }, null);

        private byte[] Jpeg(byte[] bytes) => ToJpeg(bytes, _maxImageBytes);

        private List<string> Image(byte[] bytes, string ext)
        {
            var images = ext.ToLowerInvariant() is ".tif" or ".tiff" ? TiffPages(bytes, _maxImageBytes) : new List<byte[]> { Jpeg(bytes) };
            return images.Select(AskImage).ToList();
        }

        private string Ask(JsonObject block, string extra)
        {
            var res = _claude.CreateAsync(new JsonObject
            {
                ["model"] = _model,
                ["max_tokens"] = 16000,
                ["messages"] = new JsonArray(new JsonObject
                {
                    ["role"] = "user",
                    ["content"] = new JsonArray(block, new JsonObject { ["type"] = "text", ["text"] = Instructions + (extra == null ? "" : "\n" + extra) }),
                }),
            }, _ct).GetAwaiter().GetResult();
            return string.Join("\n", res["content"]!.AsArray().Where(b => b?["type"]?.GetValue<string>() == "text").Select(b => b!["text"]!.GetValue<string>())).Trim();
        }

        // ------------------------------------------------------------------ image handling

        /// <summary>Decodes any image Skia supports, applies EXIF orientation, downsizes and re-encodes as JPEG.</summary>
        public static byte[] ToJpeg(byte[] bytes, int maxBytes = 0)
        {
            using var codec = SKCodec.Create(new MemoryStream(bytes))
                ?? throw new AiException("This image format can't be read here. Please upload it as JPG, PNG or PDF (iPhone HEIC photos: Settings > Camera > Formats > Most Compatible).");
            using var raw = SKBitmap.Decode(codec) ?? throw new AiException("The image couldn't be decoded.");
            using var oriented = Orient(raw, codec.EncodedOrigin);
            return Encode(oriented, maxBytes);
        }

        /// <summary>JPEG at up to 2000 px. With a byte budget: grayscale, then lower quality, then a smaller edge until it fits
        /// (text stays readable down to ~1000 px for a letter page).</summary>
        public static byte[] Encode(SKBitmap bmp, int maxBytes = 0)
        {
            if (maxBytes <= 0) return EncodeAt(bmp, MaxEdge, 85, false);
            byte[] last = null;
            foreach (var edge in new[] { MaxEdge, 1700, 1400, 1200, 1000, 800 })
                foreach (var quality in new[] { 80, 65, 50, 40 })
                {
                    last = EncodeAt(bmp, edge, quality, true);
                    if (last.Length <= maxBytes) return last;
                }
            return last;
        }

        private static byte[] EncodeAt(SKBitmap bmp, int maxEdge, int quality, bool gray)
        {
            var scale = Math.Min(1.0, (double)maxEdge / Math.Max(bmp.Width, bmp.Height));
            var w = Math.Max(1, (int)(bmp.Width * scale)); var h = Math.Max(1, (int)(bmp.Height * scale));
            using var surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
            surface.Canvas.Clear(SKColors.White); // transparent PNGs become white, not black
            using var paint = new SKPaint();
            if (gray) paint.ColorFilter = SKColorFilter.CreateColorMatrix(new float[] {
                0.299f, 0.587f, 0.114f, 0, 0,  0.299f, 0.587f, 0.114f, 0, 0,  0.299f, 0.587f, 0.114f, 0, 0,  0, 0, 0, 1, 0 });
            using var src = SKImage.FromBitmap(bmp);
            surface.Canvas.DrawImage(src, new SKRect(0, 0, w, h), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
            using var img = surface.Snapshot();
            using var data = img.Encode(SKEncodedImageFormat.Jpeg, quality);
            return data.ToArray();
        }

        private static SKBitmap Orient(SKBitmap src, SKEncodedOrigin origin)
        {
            int degrees = origin switch { SKEncodedOrigin.BottomRight => 180, SKEncodedOrigin.RightTop => 90, SKEncodedOrigin.LeftBottom => 270, _ => 0 };
            if (degrees == 0) return src.Copy();
            var swap = degrees != 180;
            var dst = new SKBitmap(swap ? src.Height : src.Width, swap ? src.Width : src.Height);
            using var canvas = new SKCanvas(dst);
            canvas.Translate(dst.Width / 2f, dst.Height / 2f);
            canvas.RotateDegrees(degrees);
            canvas.Translate(-src.Width / 2f, -src.Height / 2f);
            canvas.DrawBitmap(src, 0, 0);
            return dst;
        }

        /// <summary>Every page of a (multi-page) TIFF scan as JPEG.</summary>
        private static List<byte[]> TiffPages(byte[] bytes, int maxBytes)
        {
            var result = new List<byte[]>();
            using var tif = Tiff.ClientOpen("upload", "r", new MemoryStream(bytes), new TiffStream()) ?? throw new AiException("Not a valid TIFF file.");
            do
            {
                var w = tif.GetField(TiffTag.IMAGEWIDTH)[0].ToInt();
                var h = tif.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
                if ((long)w * h > 80_000_000) throw new AiException("TIFF page too large to read.");
                var raster = new int[w * h];
                if (!tif.ReadRGBAImageOriented(w, h, raster, Orientation.TOPLEFT)) continue;
                using var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul));
                Marshal.Copy(raster, 0, bmp.GetPixels(), raster.Length);
                result.Add(Encode(bmp, maxBytes));
            } while (result.Count < 60 && tif.ReadDirectory());
            return result;
        }
    }
}
