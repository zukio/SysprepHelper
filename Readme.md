# SysprepHelper

SysprepHelper は、Windows のマスターイメージ作成を支援する WPF アプリケーションです。
事前チェック、Sysprep の実行、失敗の原因特定と修復を行います。

| ![SysprepHelper](./assets/screenshots/ui.png) | ![SysprepHelper](./assets/screenshots/ui_en.png) |
| :-------------------------------------------: | :----------------------------------------------: |

Windows 11 Pro x64 で動作確認済

> **警告**
> Sysprep は Windows のシステム状態を変更し、実行後にシャットダウンします。
> バックアップを取得していない環境では実行しないでください。本ソフトウェアはいかなる保証も伴いません。ご利用は自己責任でお願いいたします。

> **Warning**
> This software is provided "AS IS" without warranty of any kind, under the MIT License.
> Use at your own risk. Always create a full system backup and test the tool in a virtual machine or on a non-production PC before use.

## Installation

最新の[Releases](https://github.com/zukio/SysprepHelper/releases)をダウンロード。

1. USB メモリなどに解凍する。
2. 対象の Windows にUSBを挿す。
3. `SysprepHelper.exe` を実行する。

## Usage

1. `SysprepHelper.exe` を起動し、表示される確認に応じる。
2. 画面の事前チェックを確認する。
   - Store 自動更新の無効化または確認済み設定
   - Windows Update の処理状態と再起動要求
   - ネットワークの切断
   - バックアップ取得の手動確認
3. すべての必須チェックを完了し、Sysprep 実行
4. ローカル管理者アカウントの情報を入力する。
5. 成功後のシャットダウンを確認し、再び起動する前にマスターイメージを取得する。
6. Sysprep が失敗した場合は、ログから特定されたパッケージと修復結果を確認する。
7. USBに資格情報を含む一時ファイルが保存されていた場合は削除して終了。

Sysprep 完了時は `sysprep.exe /generalize /oobe /shutdown /unattend:<応答ファイル>` を実行します。
シャットダウン後は Windows を再起動せず、WinPE からバックアップを取得します。

## 主な機能

Windows をクローンする際、
Microsoft は Sysprep による一般化を推奨していますが、
一方でその実行を阻害するMicrosoft Storeアプリを強制的に自動インストールし、
「Sysprepしてエラーが出たらアンインストール」を繰り返す対処法を案内しています。
本アプリケーションは、そのような環境での Sysprep 実行を支援することを目的としています。

| ![SysprepHelper](./assets/screenshots/ui_01.png) | ![SysprepHelper](./assets/screenshots/ui_01_en.png) |
| :----------------------------------------------: | :-------------------------------------------------: |

- OS ドライブの BitLocker・デバイスの暗号化を確認し、担当者の承認後に解除を開始して完全復号までの進捗を表示
- Store アプリの自動更新設定を確認、無効化、設定解除
- Windows Update の処理状態、再起動待ちの原因、未適用更新を確認
- ネットワーク接続状態を確認し、Windows の接続設定を開く
- EFS 暗号化ファイル・フォルダーを「検索」ボタンで任意に非同期検索。検出時は対象パスと警告を表示して Sysprep の実行を禁止する。未検索でも実行でき、検索中はほかの準備作業や中断操作が可能（15分でタイムアウト）
- ゴミ箱の状態を確認し、必要に応じて空にする操作を提供
- バックアップ取得の確認と必須チェックの再確認を行い、実行条件を満たした場合のみ Sysprep を実行
- 展開先のローカル管理者アカウント名・パスワードの入力を支援。現在のユーザー名を初期値とし、パスワードの再入力による一致確認や Windows パスワードポリシーとの比較を行う
- 入力した認証情報をもとに応答ファイルを実行直前に生成し、終了結果の取得後と次回起動時にアプリが生成した一時ファイルを削除
- Sysprep のプロセス終了コードと今回の実行ログをもとに成否を判定し、エラーと原因となった Appx パッケージを表示
- 担当者の確認後に原因パッケージの全ユーザー登録とプロビジョニングを削除し、修復結果の確認と Sysprep の再実行を支援
- 実行ログと対応履歴を USB 側に保存（認証情報は記録しない）
  - `history.json` に対応履歴を保存し、`logs/<実行ID>/` に今回の `setupact.log` と `setuperr.log` 相当の内容、実行結果を保存。プロセス終了コードとログ内エラーコードを区別して記録します。

## 開発

開発にあたり、認証情報を Git にアップしないでください。

### 必要なもの

- Windows 11
- .NET 10 SDK
- Visual Studio 2026（18.0 以降）などの WPF 開発環境（任意）
- Windows 11 x64 の検証環境（実機検証を行う場合）

### 実行

管理者権限の PowerShell でリポジトリのルートから実行します。

```powershell
dotnet run --project .\SysprepHelper.csproj
```

- 管理者権限で実行
- USB メモリなどから直接実行できる Self-contained 配布を想定

表示言語は Windows の表示言語に従います。日本語環境では日本語、それ以外では英語を使用します。
Debug ビルドでは起動引数 `--lang` で表示言語を指定できます。

```powershell
dotnet run --project .\SysprepHelper.csproj -- --lang ja-JP
dotnet run --project .\SysprepHelper.csproj -- --lang en-US
dotnet run --project .\SysprepHelper.csproj -- --lang zh-CN
dotnet run --project .\SysprepHelper.csproj -- --lang ko-KR
```

中国語・韓国語の指定では英語にフォールバックします。

### テスト

```powershell
dotnet test .\Tests\SysprepHelper.Tests.csproj
```

開発 PC 上では、実際の Sysprep、Appx 削除、シャットダウンを実行しないでください。
テストはダミーサービスまたは過去のログを使用して検証します。

### Self-contained ビルド

Visual Studio で `SysprepHelper.sln` を開き、構成を `Release` に変更してビルドすると、
`bin/Release/net10.0-windows/win-x64/` に .NET ランタイムを含む実行ファイル一式が生成されます。

USB 配布用の Single-file 形式を生成するには、次の手順で発行します。

1. ソリューション エクスプローラーで `SysprepHelper` プロジェクトを右クリックし、「発行」を選択する。
2. 発行プロファイル `UsbWinX64` を選択する。
3. 「発行」を実行する。

コマンドラインからも同じ発行プロファイルを利用できます。

```powershell
dotnet publish .\SysprepHelper.csproj -c Release -p:PublishProfile=UsbWinX64
```

発行先はプロジェクト直下の `publish/win-x64/` です。

```text
publish/win-x64/
├── SysprepHelper.exe    約135 MB
└── unattend.template.xml
```

`SysprepHelper.exe` と `unattend.template.xml` を同じフォルダーに置いた状態で USB メモリへコピーします。
USB からの起動、オフライン動作、実機の Sysprep は別途検証が必要です。

## 参考資料

- [Fix Sysprep Appx errors.ps1](https://github.com/guyrleech/Microsoft/blob/master/Fix%20Sysprep%20Appx%20errors.ps1)
- [Windows Setup Automation Overview](https://learn.microsoft.com/windows-hardware/manufacture/desktop/windows-setup-automation-overview)

## License

MIT License
