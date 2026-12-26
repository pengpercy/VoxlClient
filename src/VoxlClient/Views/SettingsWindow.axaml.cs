using Avalonia.Controls;
using VoxlClient.Helpers;

namespace VoxlClient.Views;

public partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();
        WindowsResizeFrame.Attach(this);
        MacTitleBarInsets.AttachTrafficLightsCentering(this, 44);
    }
}
