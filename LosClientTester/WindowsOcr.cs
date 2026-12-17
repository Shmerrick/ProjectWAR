using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

namespace LosClientTester
{
    public sealed class OcrWord
    {
        public string Text;
        public double X, Y, Width, Height;
    }

    /// <summary>
    /// One recognized frame. Word boxes are in the recognizer's own space: its image may be scaled down
    /// (Scale maps back) and, when it judges the text tilted, straightened by TextAngle degrees about the
    /// image center. <see cref="ToScreen"/> undoes both.
    /// </summary>
    public sealed class OcrFrame
    {
        public int Width, Height;
        public double ScaleX, ScaleY;
        public double TextAngle, RecognizerWidth, RecognizerHeight;

        /// <summary>A point in recognizer space to frame pixels.</summary>
        public Point ToScreen(double x, double y)
        {
            if (TextAngle != 0)
            {
                // Rotating back by TextAngle recovers where the text really is. A frame read at -12 degrees
                // (slanted banners on the character screen) put DONE 120 pixels off without this.
                double a = TextAngle * Math.PI / 180, cx = RecognizerWidth / 2, cy = RecognizerHeight / 2;
                double dx = x - cx, dy = y - cy;
                x = cx + dx * Math.Cos(a) - dy * Math.Sin(a);
                y = cy + dx * Math.Sin(a) + dy * Math.Cos(a);
            }
            return new Point((int)(x * ScaleX), (int)(y * ScaleY));
        }
        public List<List<OcrWord>> Lines = new List<List<OcrWord>>();
    }

    /// <summary>
    /// Windows' built-in OCR (Windows.Media.Ocr), reached through the WinRT projection .NET Framework
    /// provides at run time, so the build needs no Windows SDK. It is the recognizer the PowerShell
    /// LocalVision module used, called the same way: encode the frame, decode it to a SoftwareBitmap
    /// no larger than the engine's limit, recognize.
    /// </summary>
    public sealed class WindowsOcr
    {
        readonly object _engine;
        readonly MethodInfo _asTask, _asStream, _createDecoder, _recognize;
        readonly Type _decoderType, _bitmapType, _resultType, _transformType;
        readonly double _maxDimension;

        static Type WinRt(string name, string assembly) =>
            Type.GetType(name + ", " + assembly + ", ContentType=WindowsRuntime", true);

        public WindowsOcr()
        {
            var bridge = Assembly.Load("System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
            _asTask = bridge.GetType("System.WindowsRuntimeSystemExtensions", true).GetMethods().First(m =>
                m.Name == "AsTask" && m.IsGenericMethodDefinition && m.GetParameters().Length == 1 &&
                m.GetParameters()[0].ParameterType.Name == "IAsyncOperation`1");
            _asStream = bridge.GetType("System.IO.WindowsRuntimeStreamExtensions", true).GetMethod("AsRandomAccessStream", new[] { typeof(Stream) });

            var languageType = WinRt("Windows.Globalization.Language", "Windows.Globalization");
            var engineType = WinRt("Windows.Media.Ocr.OcrEngine", "Windows.Foundation");
            _decoderType = WinRt("Windows.Graphics.Imaging.BitmapDecoder", "Windows.Graphics.Imaging");
            _bitmapType = WinRt("Windows.Graphics.Imaging.SoftwareBitmap", "Windows.Graphics.Imaging");
            _transformType = WinRt("Windows.Graphics.Imaging.BitmapTransform", "Windows.Graphics.Imaging");
            _resultType = WinRt("Windows.Media.Ocr.OcrResult", "Windows.Foundation");

            object language = Activator.CreateInstance(languageType, "en-US");
            _engine = engineType.GetMethod("TryCreateFromLanguage").Invoke(null, new[] { language });
            if (_engine == null) throw new InvalidOperationException("Windows OCR needs the English (en-US) language pack installed.");
            _maxDimension = Convert.ToDouble(engineType.GetProperty("MaxImageDimension").GetValue(null));
            _createDecoder = _decoderType.GetMethods().First(m => m.Name == "CreateAsync" && m.GetParameters().Length == 1);
            _recognize = _engine.GetType().GetMethod("RecognizeAsync");
        }

        object Await(object operation, Type result)
        {
            var task = (Task)_asTask.MakeGenericMethod(result).Invoke(null, new[] { operation });
            task.Wait();
            return task.GetType().GetProperty("Result").GetValue(task);
        }

        static object Get(object target, string property) => target.GetType().GetProperty(property).GetValue(target);

        public OcrFrame Read(Bitmap bitmap)
        {
            using (var memory = new MemoryStream())
            {
                bitmap.Save(memory, ImageFormat.Bmp);
                memory.Position = 0;
                var stream = (IDisposable)_asStream.Invoke(null, new object[] { memory });
                try
                {
                    object decoder = Await(_createDecoder.Invoke(null, new object[] { stream }), _decoderType);
                    double width = Convert.ToDouble(Get(decoder, "PixelWidth")), height = Convert.ToDouble(Get(decoder, "PixelHeight"));
                    double scale = Math.Min(1.0, _maxDimension / Math.Max(width, height));
                    object transform = Activator.CreateInstance(_transformType);
                    _transformType.GetProperty("ScaledWidth").SetValue(transform, (uint)Math.Max(1, Math.Floor(width * scale)));
                    _transformType.GetProperty("ScaledHeight").SetValue(transform, (uint)Math.Max(1, Math.Floor(height * scale)));
                    var getBitmap = _decoderType.GetMethods().First(m => m.Name == "GetSoftwareBitmapAsync" && m.GetParameters().Length == 5);
                    var p = getBitmap.GetParameters();
                    object request = getBitmap.Invoke(decoder, new[] {
                        Enum.Parse(p[0].ParameterType, "Bgra8"), Enum.Parse(p[1].ParameterType, "Ignore"), transform,
                        Enum.Parse(p[3].ParameterType, "IgnoreExifOrientation"), Enum.Parse(p[4].ParameterType, "DoNotColorManage") });
                    var software = (IDisposable)Await(request, _bitmapType);
                    try
                    {
                        object result = Await(_recognize.Invoke(_engine, new object[] { software }), _resultType);
                        double recognizerWidth = Convert.ToDouble(Get(software, "PixelWidth"));
                        double recognizerHeight = Convert.ToDouble(Get(software, "PixelHeight"));
                        object angle = Get(result, "TextAngle"); // double?, null when the text is level
                        var frame = new OcrFrame
                        {
                            Width = (int)width, Height = (int)height,
                            ScaleX = width / recognizerWidth, ScaleY = height / recognizerHeight,
                            RecognizerWidth = recognizerWidth, RecognizerHeight = recognizerHeight,
                            TextAngle = angle == null ? 0 : Convert.ToDouble(angle)
                        };
                        foreach (object line in (IEnumerable)Get(result, "Lines"))
                        {
                            var words = new List<OcrWord>();
                            foreach (object word in (IEnumerable)Get(line, "Words"))
                            {
                                object box = Get(word, "BoundingRect");
                                words.Add(new OcrWord
                                {
                                    Text = (string)Get(word, "Text"),
                                    X = Convert.ToDouble(Get(box, "X")), Y = Convert.ToDouble(Get(box, "Y")),
                                    Width = Convert.ToDouble(Get(box, "Width")), Height = Convert.ToDouble(Get(box, "Height"))
                                });
                            }
                            frame.Lines.Add(words);
                        }
                        return frame;
                    }
                    finally { software.Dispose(); }
                }
                finally { stream.Dispose(); }
            }
        }

        static string Normalize(string text) =>
            new string(text.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

        /// <summary>
        /// Centers of each place the text appears as whole words, allowing the recognizer to split a
        /// word ("Nordland" read as "Nord land"). Region is [left, top, right, bottom] in fractions.
        /// </summary>
        public static List<Point> Find(OcrFrame frame, string text, double[] region)
        {
            string wanted = Normalize(text);
            var found = new List<Point>();
            foreach (var words in frame.Lines)
            {
                for (int i = 0; i < words.Count; i++)
                {
                    string value = "";
                    for (int j = i; j < words.Count; j++)
                    {
                        string part = Normalize(words[j].Text);
                        if (part.Length == 0) break;
                        value += part;
                        if (!wanted.StartsWith(value, StringComparison.Ordinal)) break;
                        if (value != wanted) continue;
                        OcrWord first = words[i], last = words[j];
                        var center = frame.ToScreen((first.X + last.X + last.Width) / 2, first.Y + first.Height / 2);
                        int x = center.X, y = center.Y;
                        if (region == null || (x >= region[0] * frame.Width && x < region[2] * frame.Width &&
                                               y >= region[1] * frame.Height && y < region[3] * frame.Height))
                            found.Add(new Point(x, y));
                        break;
                    }
                }
            }
            return found;
        }
    }
}
