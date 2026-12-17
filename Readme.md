# SysprepHelper

Windows 11 Pro x64 向けのマスターイメージ作成支援ツールです。事前チェック、Sysprep 実行、ログに基づく Appx の修復を同じ画面で行えます。

Windows に .NET 10 SDK をインストールし、管理者権限の PowerShell で実行します。

```powershell
dotnet run --project .\SysprepHelper.csproj
```

Store アプリの「無効化」は `AutoDownload` に DWORD の `2` を設定します。「設定解除」はその値だけを削除し、Microsoft Store アプリ側で自動更新を管理できる状態に戻します。操作後の表示条件は [仕様書](docs/specification.md) を参照してください。

USB 上の `SysprepHelper.exe` と同じフォルダーに、認証情報が空欄の `unattend.template.xml` を置きます。実行確認画面で展開先のローカル管理者名とパスワードを入力すると、アプリは実行直前に USB の `.sysprephelper/` に応答ファイルを生成します。処理終了時と次回起動時にアプリの生成ファイルを削除します。削除に失敗した場合は、案内されたファイルを手動で削除してください。

Sysprep 成功時は PC がシャットダウンします。シャットダウン後は Windows を再起動せず、WinPE 版 True Image でバックアップします。Windows Setup が Panther に保存するキャッシュは Windows 側で管理されます。OOBE 前のイメージには応答ファイルのキャッシュが含まれる可能性があります。 [Microsoft Learn](https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/windows-setup-automation-overview#sensitive-data-in-answer-files)

診断ログと対応履歴は実行ファイルと同じドライブに保存します。

ホストサービスの起動・終了処理では、UI スレッドを待機しないでください。
