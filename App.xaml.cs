using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PadGlow;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is ["--self-test", var screenshot])
        {
            var failed = 0;
            var testProfile = Path.GetFullPath(screenshot) + "." + Guid.NewGuid().ToString("N") + ".profile.json";
            try
            {
                SelfTest.Run();
                var window = new MainWindow(testProfile);
                window.VerifyControls();
                window.VerifySavedRainbow();
                var content = (FrameworkElement)window.Content;
                content.Measure(new Size(900, 680));
                content.Arrange(new Rect(0, 0, 900, 680));
                content.UpdateLayout();
                var bitmap = new RenderTargetBitmap(900, 680, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(content);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var stream = File.Create(screenshot);
                encoder.Save(stream);
            }
            catch (Exception error)
            {
                File.WriteAllText(screenshot + ".error.txt", error.ToString());
                failed = 1;
            }
            finally
            {
                File.Delete(testProfile);
            }
            Shutdown(failed);
            return;
        }

        MainWindow = new MainWindow();
        MainWindow.Show();
    }
}
