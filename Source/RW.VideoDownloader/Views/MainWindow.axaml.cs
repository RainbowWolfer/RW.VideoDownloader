using Avalonia.Controls;

namespace RW.VideoDownloader.Views;

public partial class MainWindow : Window {
	public MainWindow() {
		// 由 Avalonia XAML 源生成器编译期生成（替代 WPF 的 BAML 运行时加载），
		// 本项目采用无容器模式，DataContext 由创建方（App.axaml.cs）显式注入。
		InitializeComponent();
	}
}
