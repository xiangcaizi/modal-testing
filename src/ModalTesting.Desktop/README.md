# Desktop

WPF 主窗口、采集页、分析页、工程树、图表和振型显示。启动时装配设备、计算与存储服务。

当前已实现主窗口、三个导航页、状态栏、关于和退出菜单。采集、分析和工程管理页面显示功能尚未实现；未装配真实服务。

后续按需增加 Views、ViewModels、Controls、Resources、Bootstrap。数值计算放在 Numerics，文件读写放在 Storage。

当前菜单的窗口操作位于代码后置文件；引入数据交互时增加 ViewModel，业务规则仍放入 Core。
