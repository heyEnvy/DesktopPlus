using System.Windows;
using System.Windows.Controls;

namespace DesktopPlus.Media;

public partial class MediaPanel : UserControl
{
    public MediaPanel()
    {
        InitializeComponent();
        DataContext = MediaSession.Instance;
    }

    private void Previous_Click(object sender, RoutedEventArgs e) => MediaSession.Instance.Previous();

    private void PlayPause_Click(object sender, RoutedEventArgs e) => MediaSession.Instance.PlayPause();

    private void Next_Click(object sender, RoutedEventArgs e) => MediaSession.Instance.Next();
}
