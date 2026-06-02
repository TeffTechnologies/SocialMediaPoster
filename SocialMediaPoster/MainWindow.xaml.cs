using System.Windows;
using SocialMediaPoster.ViewModels;

namespace SocialMediaPoster;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel();
    }
}