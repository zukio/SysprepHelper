# SysprepHelper 開発

## 1. 開発目的

レンタルPCのマスターイメージ作成を支援するWindowsアプリケーションを開発する。

現在のPCの状態を取得し、問題を発見し、対処するアプリとする。

保守担当者がWindowsの内部仕様やPowerShellを理解していなくても、画面の指示に従うだけでSysprepの実行・復旧作業を完結できることを目的とする。

## 2. UIイメージ

GUIはチェックリスト形式とし、担当者が正しい実行手順を追えるようにする。

![ui](UIDesign.png)

- 添付のUIデザインを基準とする。
- Lightテーマ、WPF / MVVMで実装する。
- フォント：Segoe UI / Yu Gothic UI
- 実行前チェックと実行結果を同一画面に配置する。
- 正常時は左端にチェックマークを表示し、要対応・確認不能の場合は理由を表示する。Store の「設定解除」、Windows Update の「更新設定」、ネットワークの「接続設定」は正常時にも表示する。
  - ![確認済み](../assets/icons/ok.svg) 確認済み：チェックマークを表示
  - ![要対応](../assets/icons/break.svg) 要対応：理由と対処方法を表示し、画面から操作できる項目には対処ボタンを表示
  - ![確認不能](../assets/icons/unknown.svg) 確認不能：理由を表示
  - ![通知](../assets/icons/info.svg) 通知：未適用の更新など、実行を妨げない情報を表示
  - アイコンはSVGにして着色
- Windows UpdateにはWindows設定を開く「更新設定」ボタンを常時表示する。
- バックアップの確認のみ手動チェックボックスとする。
- 実行結果パネルは初期状態で非表示とし、実行時に展開する。
- 処理状態に応じて各ボタンの有効・無効を制御する。

### カラーパレット

背景: \#FFFFFF  
ヘッダー: \#EAF0F7  
結果パネル: \#F8F9FB  
プライマリ: \#0067C0  
正常: \#16803C  
警告: \#D97706  
エラー: \#DC2626  
基本テキスト: \#1F2937  
補助テキスト: \#64748B  
境界線: \#D5D9DF  
無効ボタン: \#E5E7EB

配色はLight版スケッチを基準とし、エラー色・無効ボタン色を補足定義した。カラーはWPFの`ResourceDictionary`で一元管理する。

### UIデザイン規約

- デザインはResourceDictionaryで一元管理する。
- 配色、フォント、文字サイズ、余白、角丸などは共通リソースとして定義する。
- UIコンポーネントの外観はStyleおよびControlTemplateで定義する。
- 各画面のXAMLでは共通リソースとStyleを参照し、デザイン値の直接記述は原則避ける。
- レイアウトとデザイン定義の責務を分離する。
- 共通デザインの変更が個々の画面の修正を必要としない構成とする。

## 3. 機能要件

- Storeアプリ自動更新の設定確認・無効化・設定解除
- Windows Updateの完了確認
- SavePointの取得確認
- ネットワークの切断確認
- unattend.xml → アプリ内部で管理
  - 認証情報を含む実運用用の unattend.xml は公開リポジトリに含めないこと。
- Sysprep実行・再実行
- エラーログの表示・自動解析
- Appxパッケージの状態取得・削除
- 対応履歴の保存

PowerShellはバックグラウンドで実行する。

## 4. 処理フロー

### ① 管理者権限で起動する

アプリケーションマニフェストに `requireAdministrator` を指定する。

### ② 事前チェック

1. システム情報
   - Windowsエディション・バージョン・ビルド番号を取得する。

2. Storeアプリの自動更新

   `HKLM\SOFTWARE\Policies\Microsoft\WindowsStore` の `AutoDownload` を確認する。

   | 現在の設定 | チェック結果 | 表示する操作 |
   | --- | --- | --- |
   | 未設定、または DWORD の `2` 以外 | 要対応 | 「無効化」で `AutoDownload` に DWORD の `2` を設定する |
   | DWORD の `2` が設定済み | 確認済み | 「設定解除」で `AutoDownload` の値だけを削除する |
   | 設定を取得できない | 確認不能 | 取得できなかった理由を表示し、「再チェック」で確認する |

   「設定解除」は、このポリシーによる制御を外し、Microsoft Store アプリ側で自動更新を管理できる状態に戻す。どちらの操作後も設定値を再取得し、チェック結果とボタン表示を更新する。

3. Windows Update

   Microsoft公式のWindows Update Agent（WUA）APIをC#から利用する。
   - 更新処理中か：`IUpdateInstaller.IsBusy`
   - 再起動が必要か：`ISystemInformation.RebootRequired`
   - 未適用の更新：更新処理中・再起動待ちのどちらでもない場合に、`IUpdateSearcher.Online = false` を設定し、`Search("IsInstalled=0 AND IsHidden=0")` でローカルの更新情報を検索する。検索結果は Windows が保持している情報に基づくため、最新の更新状況を保証しない。

   | 判定 | 表示と実行条件 |
   | --- | --- |
   | 更新処理なし・再起動不要・検索結果が 0 件 | 「確認済み」を表示する。 |
   | 更新処理なし・再起動不要・未適用更新あり | 「通知」を表示する。ほかの実行条件を満たせば Sysprep を実行できる。 |
   | 更新処理中または再起動待ち | 「要対応」を表示し、処理の完了または再起動後の再チェックを案内する。 |
   | 更新処理・再起動要求の取得失敗 | 「確認不能」を表示する。更新処理中または再起動待ちを確認できた場合は「要対応」を優先する。 |
   | 未適用更新の検索だけが失敗 | 検索結果は「確認不能」として表示する。更新処理なし・再起動不要が確認済みで、ほかの実行条件を満たせば Sysprep を実行できる。 |

   「更新設定」ボタンからWindowsの設定画面を開く。

   [image](https://www.google.com/s2/favicons?domain=https://learn.microsoft.com&sz=32)

4. インターネット接続

   Network List Manager API から IPv4・IPv6 のインターネット接続状態を取得する。いずれかにインターネット接続があれば「要対応」、両方ともインターネット接続がなければ「確認済み」、取得に失敗した場合は「確認不能」とする。

   「インターネットから切断する」の右端に、接続状態を問わず「接続設定」を表示する。`ms-settings:network-status` で Windows の「ネットワークとインターネット」を開く。担当者が有線 LAN・Wi-Fi を切断し、「再チェック」で切断後の状態を確認する。

5. バックアップイメージ

   担当者による手動チェックボックスとする。

   実行に必要なチェックとバックアップ確認が完了した場合のみ Sysprep 実行を許可する。

### ③ Sysprep実行

既存の運用で使用している、[Run-Sysprep.cmd](L:\Cloud\Project2\職場の通常業務以外\Windowsクローン作業資料\Programs_Setup\Run-Sysprep.cmd)、[unattend.xml](L:\Cloud\Project2\職場の通常業務以外\Windowsクローン作業資料\Programs_Setup\unattend.xml)を利用する。

[Sysprep を用いたイメージクローン 検証：レンタルPC版](https://app.notion.com/p/3aa711e17cdd80f19669da4429364262)

1. Sysprep実行ボタン

   `Run-Sysprep.cmd` の処理をC#に移植する。

   ```csharp
   sysprep.exe /generalize /oobe /shutdown /unattend:"<unattend.xmlの絶対パス>"
   ```

2. Sysprep失敗時

   [Fix Sysprep Appx errors.ps1](https://github.com/guyrleech/Microsoft/blob/master/Fix%20Sysprep%20Appx%20errors.ps1?utm_source=chatgpt.com) のログ解析処理をC#に移植する。
   - `setupact.log` から今回のエラーを抽出する。
   - 正規表現で原因パッケージの完全名を取得する。
   - 原因と対処内容をGUIに表示する。

3. パッケージ削除ボタン

   担当者の確認後、C#からPowerShellを呼び出す。

   ```csharp
   Remove-AppxPackage -Package $packageFullName -ErrorAction Stop
   ```

   削除結果を確認する。削除不能・原因不明の場合はエラーを表示する。

### ④ Sysprep再実行

Sysprep の再実行は、現在の必須チェックとバックアップ確認が完了し、処理中の操作がない場合に許可する。原因不明・修復失敗・同一原因の再発は実行結果として表示する。原因パッケージを特定できない場合はパッケージ削除を無効にする。

③〜④を繰り返す。

**補足・未検証事項**

- Store自動更新抑制の実効性、Windows Updateの状態判定精度、インターネット切断判定、全ユーザーに対するAppx削除方法は実機検証が必要。

変更があります。主に以下の4点です。

- Appx一覧の取得は事前チェックから除外し、修復時の必要に応じた取得に変更。
- 対応履歴の事前チェック時の参照を廃止。
- Windows Update Agent APIとネットワーク状態取得を追加。
- アプリ名を `SysprepHelper` に統一。

## 5. データ構造

### 入力データ

- Windowsシステム情報
- Storeアプリ自動更新設定：レジストリ
- Windows Update状態：WUA API
- ネットワーク接続状態
- Sysprep実行ログ：`Sysprep\Panther\setupact.log`、`setuperr.log`
- Windows展開設定：`unattend.xml`
- Appxパッケージ情報：修復時に必要に応じて取得

### 対応履歴

`history.json` に以下の情報を保存する。

- パッケージ名・完全名
- エラーコード・メッセージ
- 修復方法・実行結果
- Windowsビルド番号
- 発生日時

対応履歴は保守・調査目的で保存し、パッケージの削除判定には使用しない。

具体的なデータモデルは実データの取得・検証後に確定する。

## 6. 技術構成・配布方法

- WPF / MVVM：GUI
- C#：処理フロー・状態管理
- PowerShell：Appxパッケージ管理
- Microsoft.Win32：レジストリ操作
- Windows Update Agent API：Windows Update状態取得
- Network List Manager API：IPv4・IPv6 のインターネット接続状態取得
- System.Diagnostics.Process：外部コマンド・Sysprep実行
- System.IO：ログ読み込み・保存
- System.Text.RegularExpressions：ログ解析
- System.Text.Json：対応履歴管理

対象環境はWindows 11 Pro x64とする。

.NET Self-contained形式で配布し、管理者権限でUSBメモリから直接実行できるようにする。

```
SysprepHelper/
├─ SysprepHelper.exe
├─ unattend.xml
├─ history.json
└─ logs/
```

- インストール不要
- オフライン動作
- ドライブレター非依存
- 履歴・ログはUSB側に保存
- `unattend.xml` はアプリ側で管理
- 認証情報はログに出力しない

参考コードを転用する場合はMITライセンスに従う。

※配布構成はSingle-file形式を想定。
