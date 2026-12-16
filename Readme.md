# mvvmDITemplate

.NET 10 と CommunityToolkit.Mvvm を使用した、DI 対応 WPF テンプレートです。

Windows に .NET 10 SDK をインストールし、以下で実行します。

```powershell
dotnet run --project .\mvvmDITemplate.csproj
```

ホストサービスの起動・終了処理では、UI スレッドを待機しないでください。
