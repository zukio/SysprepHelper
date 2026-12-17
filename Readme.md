# SysprepHelper

Windows 11 Pro x64 向けのマスターイメージ作成支援ツールです。Phase 2 では実機の事前チェックを行い、Sysprep 実行と修復はデモで確認できます。

Windows に .NET 10 SDK をインストールし、管理者権限の PowerShell で実行します。

```powershell
dotnet run --project .\SysprepHelper.csproj
```

Store アプリの「無効化」は `AutoDownload` に DWORD の `2` を設定します。「設定解除」はその値だけを削除し、Microsoft Store アプリ側で自動更新を管理できる状態に戻します。操作後の表示条件は [仕様書](docs/specification.md) を参照してください。

ホストサービスの起動・終了処理では、UI スレッドを待機しないでください。
