using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using DesktopPlus.Config;

namespace DesktopPlus.Widgets;

/// <summary>A photo or a looping, muted video of your choice, with its own width, corner radius and shadow.</summary>
internal sealed class GalleryWidget : ContentControl
{
    public const string Filter = "Photos and videos|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.heic;*.mp4;*.m4v;*.mov;*.wmv;*.avi;*.mkv;*.webm|All files|*.*";
    private static readonly string[] VideoTypes = [".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mkv", ".webm"];

    private MediaElement? _video;
    private int _loading;
    private MenuItem? _choose;

    public GalleryWidget()
    {
        Loaded += (_, _) =>
        {
            Settings.Instance.PropertyChanged += Changed;
            Performance.Changed += Play;
            AddMenu();
            Build();
        };
        Unloaded += (_, _) =>
        {
            Settings.Instance.PropertyChanged -= Changed;
            Performance.Changed -= Play;
            StopVideo();
        };
    }

    public static bool IsVideo(string path) => VideoTypes.Contains(Path.GetExtension(path).ToLowerInvariant());

    public static void Choose()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = Filter, Title = "Photo or video for the gallery" };
        if (dialog.ShowDialog() == true)
        {
            Settings.Instance.GalleryFile = dialog.FileName;
        }
    }

    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Settings.GalleryFile) or nameof(Settings.GallerySize) or nameof(Settings.GalleryRadius) or nameof(Settings.GalleryShadow))
        {
            Build();
        }
    }

    // The widget's right-click menu gets a way to swap the picture without opening Settings.
    private void AddMenu()
    {
        if (_choose == null && Window.GetWindow(this) is { ContextMenu: { } menu })
        {
            _choose = new MenuItem { Header = "Choose photo or video…" };
            _choose.Click += (_, _) => Choose();
            menu.Items.Insert(0, _choose);
            menu.Items.Insert(1, new Separator());
        }
    }

    private void Build()
    {
        Settings s = Settings.Instance;
        StopVideo();
        int loading = ++_loading;
        if (s.GalleryFile.Length == 0 || !File.Exists(s.GalleryFile))
        {
            Content = Empty(s.GallerySize, s.GalleryFile.Length > 0);
            return;
        }

        FrameworkElement picture;
        if (IsVideo(s.GalleryFile))
        {
            // A repeating clock loops without the blank frame a seek back to the start leaves.
            var clock = new MediaTimeline(new Uri(s.GalleryFile)) { RepeatBehavior = RepeatBehavior.Forever }.CreateClock(true);
            _video = new MediaElement { Clock = (MediaClock)clock, IsMuted = true, Stretch = Stretch.Uniform, Width = s.GallerySize };
            _video.MediaFailed += (_, e) => Log.Info($"Gallery video failed: {e.ErrorException?.Message}");
            picture = _video;
            Play();
        }
        else
        {
            var image = new Image { Stretch = Stretch.Uniform, Width = s.GallerySize };
            picture = image;
            string file = s.GalleryFile;
            double scale = (PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1) * 2; // sharp up to a 200% widget size
            int width = (int)Math.Ceiling(s.GallerySize * scale);
            Task.Run(() => Load(file, width)).ContinueWith(t =>
            {
                if (loading != _loading)
                {
                    return;
                }

                if (t.Result is { } bitmap)
                {
                    image.Source = bitmap;
                }
                else
                {
                    Content = Empty(Settings.Instance.GallerySize, true);
                }
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        Content = Framed(picture, s.GalleryRadius, s.GalleryShadow);
    }

    // Rounded corners clip the picture; the shadow sits on a parent, because an element's own clip would cut its shadow off.
    private static FrameworkElement Framed(FrameworkElement picture, double radius, int shadow)
    {
        var clip = new Border { Child = picture };
        clip.SizeChanged += (_, e) =>
        {
            double r = Math.Min(radius, Math.Min(e.NewSize.Width, e.NewSize.Height) / 2);
            clip.Clip = new RectangleGeometry(new Rect(e.NewSize), r, r);
        };
        if (shadow <= 0)
        {
            return clip;
        }

        double blur = 6 + 6 * shadow, depth = 1 + shadow;
        return new Border
        {
            Child = clip,
            Margin = new Thickness(blur, blur * 0.6, blur, blur + depth),
            Effect = new DropShadowEffect { BlurRadius = blur, ShadowDepth = depth, Direction = 270, Opacity = 0.3 + 0.05 * shadow, RenderingBias = RenderingBias.Performance },
        };
    }

    private static FrameworkElement Empty(double width, bool missing)
    {
        var text = WidgetParts.Text(13, subtle: true);
        text.Text = missing ? "That photo or video can't be opened." : "Show a photo or a video here.";
        text.TextWrapping = TextWrapping.Wrap;
        text.TextAlignment = TextAlignment.Center;
        text.Margin = new Thickness(0, 0, 0, 10);
        var choose = WidgetParts.Button("Choose…", Choose);
        choose.Margin = new Thickness(0);
        choose.HorizontalAlignment = HorizontalAlignment.Center;
        var card = new Border
        {
            Width = width,
            Height = Math.Round(width * 0.6),
            CornerRadius = new CornerRadius(16),
            BorderThickness = new Thickness(1.5),
            Background = new SolidColorBrush(Color.FromArgb(0x40, 0, 0, 0)),
            Child = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16), Children = { text, choose } },
        };
        card.SetResourceReference(Border.BorderBrushProperty, "WidgetTrack");
        return card;
    }

    // Decoded at the size it is shown, not the camera's full size (a 24 MP photo is about 100 MB decoded), turned upright, and the file left unlocked.
    internal static BitmapSource? Load(string file, int width)
    {
        try
        {
            var uri = new Uri(file);
            int rotation, natural;
            using (FileStream stream = File.OpenRead(file)) // a decoder made from the path would keep the file locked
            {
                BitmapFrame header = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
                rotation = Rotation(header);
                natural = rotation is 90 or 270 ? header.PixelHeight : header.PixelWidth;
            }

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = uri;
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            // Decode width counts the stored (unrotated) side.
            if (natural > width)
            {
                if (rotation is 90 or 270)
                {
                    bitmap.DecodePixelHeight = width;
                }
                else
                {
                    bitmap.DecodePixelWidth = width;
                }
            }

            bitmap.EndInit();
            BitmapSource result = rotation == 0 ? bitmap : new TransformedBitmap(bitmap, new RotateTransform(rotation));
            result.Freeze();
            return result;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException or FileFormatException or InvalidOperationException or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            Log.Info($"Gallery photo unreadable: {ex.Message}");
            return null;
        }
    }

    // Phones store photos sideways and say how to turn them in the EXIF orientation tag; WPF ignores it.
    private static int Rotation(BitmapFrame frame)
    {
        try
        {
            return (frame.Metadata as BitmapMetadata)?.GetQuery("System.Photo.Orientation") switch
            {
                (ushort)3 => 180,
                (ushort)6 => 90,
                (ushort)8 => 270,
                _ => 0,
            };
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or ArgumentException)
        {
            return 0;
        }
    }

    private void Play()
    {
        if (_video?.Clock?.Controller is not { } controller)
        {
            return;
        }

        if (Performance.Current == PerformanceMode.Extreme || Performance.FullScreen)
        {
            controller.Pause();
        }
        else
        {
            controller.Resume();
        }
    }

    private void StopVideo()
    {
        if (_video?.Clock?.Controller is { } controller)
        {
            controller.Stop();
        }

        if (_video != null)
        {
            _video.Clock = null;
            _video = null;
        }
    }
}
