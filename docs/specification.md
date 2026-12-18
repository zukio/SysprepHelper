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
- 認証情報を除いた `unattend.template.xml` を配置する。応答ファイルは GUI の入力から実行直前に生成する。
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
   - 再起動が必要か：`ISystemInformation.RebootRequired`、CBS の `RebootPending`、Windows Update の `RebootRequired` を組み合わせ、該当した要因を表示する。
   - Session Manager の `PendingFileRenameOperations` は個別に確認する。これだけが検出され、他の必須状態を確認できた場合は「通知」として再起動を推奨し、Sysprep の必須条件にはしない。
   - 未適用の更新：更新処理中・再起動待ちのどちらでもない場合に、`IUpdateSearcher.Online = false` を設定し、`Search("IsInstalled=0 AND IsHidden=0")` でローカルの更新情報を検索する。検索結果は Windows が保持している情報に基づくため、最新の更新状況を保証しない。

   | 判定 | 表示と実行条件 |
   | --- | --- |
   | 更新処理なし・再起動不要・ファイル操作待ちなし・検索結果が 0 件 | 「確認済み」を表示する。 |
   | 更新処理なし・再起動不要・未適用更新あり | 「通知」を表示する。ほかの実行条件を満たせば Sysprep を実行できる。 |
   | 更新処理中または再起動待ち | 「要対応」を表示し、処理の完了または再起動後の再チェックを案内する。 |
   | 更新処理・再起動要求の取得失敗 | 「確認不能」を表示する。更新処理中または再起動待ちを確認できた場合は「要対応」を優先する。 |
   | `PendingFileRenameOperations` のみ検出 | 「通知」として再起動を推奨する。ほかの実行条件を満たせば実行可能。 |
   | 未適用更新の検索だけが失敗 | 更新処理なし・再起動不要が確認済みであれば「確認済み」を表示し、未適用更新に関する通知は表示しない。検索失敗はログに記録する。 |

   「更新設定」ボタンからWindowsの設定画面を開く。

   [image](https://www.google.com/s2/favicons?domain=https://learn.microsoft.com&sz=32)

4. インターネット接続

   Network List Manager API から IPv4・IPv6 のインターネット接続状態を取得する。いずれかにインターネット接続があれば「要対応」、両方ともインターネット接続がなければ「確認済み」、取得に失敗した場合は「確認不能」とする。

   「インターネットから切断する」の右端に、接続状態を問わず「接続設定」を表示する。`ms-settings:network-status` で Windows の「ネットワークとインターネット」を開く。担当者が有線 LAN・Wi-Fi を切断し、「再チェック」で切断後の状態を確認する。

5. BitLocker・デバイスの暗号化

   `Get-BitLockerVolume` で Windows がインストールされている OS ボリュームの状態を取得する。`VolumeStatus` が `FullyDecrypted` かつ `EncryptionPercentage` が `0` の場合のみ「確認済み」とし、暗号化が残っている場合は「要対応」、状態を取得できない場合は「確認不能」とする。一時停止・アクティブ化待機中も完全復号が必要。担当者が「暗号化解除」を選択し確認ダイアログで承認した場合のみ OS ボリュームに対して `Disable-BitLocker` を実行する。復号中は暗号化率から進捗を定期取得し表示し、完全に復号されるまで Sysprep の実行を許可しない。

6. EFS 暗号化ファイル

   `cipher /u /n /h` を非同期に実行し、ローカルドライブの EFS 暗号化を検索する。暗号化された対象を検出した場合はパスを表示し、Sysprep 後にアクセスできなくなる可能性を警告して「要対応」とする。異常終了・エラー出力などで検索結果を確認できない場合は「確認不能」とし、暗号化を検出せず検索結果を正常に確認できた場合のみ「確認済み」とする。担当者が暗号化したユーザーで確認・解除する。起動時、手動再チェック時、および実行確認画面確定後の起動直前に検索する。無関係な設定操作後と実行確認画面の表示前は直近の EFS 検索結果を維持する。実行前は EFS の検索完了後にほかの必須状態を取得する。cipher がエラーを出さずに検索対象をスキップした場合の網羅性は保証できない。

7. ゴミ箱

   サインイン中のユーザーとアプリの実行ユーザーの SID が一致する場合に Windows のゴミ箱の項目数を取得し、空の場合は「確認済み」、項目がある場合は「通知」と「ゴミ箱を空にする」ボタン、取得できない場合は「確認不能」を表示する。SID の不一致・照合不能の場合も「確認不能」とし、ゴミ箱の削除を行わない。削除直前にも SID を照合し、空にする操作後はゴミ箱の状態を再取得する。ゴミ箱の状態は Sysprep の実行条件に含めない。

8. バックアップイメージ

   担当者による手動チェックボックスとする。

   実行に必要なチェックとバックアップ確認が完了した場合のみ Sysprep 実行を許可する。

### ③ Sysprep実行

既存の運用ファイルは `L:\Cloud\Project2\職場の通常業務以外\Windowsクローン作業資料\Programs\_Setup` の `Run-Sysprep.cmd` と `unattend.xml` を参照する。

[Sysprep を用いたイメージクローン 検証：レンタルPC版](https://app.notion.com/p/3aa711e17cdd80f19669da4429364262)

1. Sysprep実行ボタン

   `Run-Sysprep.cmd` の実行条件を引き継ぐ。実行確認画面で展開先のローカル管理者名とパスワードを入力し、成功後の自動シャットダウンと WinPE 版 True Image でのバックアップを案内する。

   現在 Windows にサインインしているユーザー名を初期値とし、空欄でないパスワードと再入力欄が一致した場合に実行ボタンを有効にする。実行ボタン押下時に `NetUserModalsGet` でローカルアカウントの最小文字数を取得し、`secedit /export /mergedpolicy` で複雑さ設定を取得する。項目が取得できない場合は `secedit /export` でローカルポリシーも確認する。取得した最小文字数と標準の複雑さ要件を入力内容と比較する。ユーザー名の変更時やポリシーに合わない場合、確認できない場合は入力した認証情報で続行するか確認する。担当者が続行を選択した場合は、その入力内容を使用する。照合のための Windows 認証は行わない。

   Sysprep 実行ボタン押下時に Store 自動更新設定、Windows Update の更新処理・再起動要求、インターネット接続状態、OS ボリュームの BitLocker・デバイスの暗号化状態を再取得し、直近の EFS 検索結果を含む必須条件とバックアップ確認を満たした場合に実行確認画面を表示する。実行確認後は EFS を1回再検索し、その完了直後にほかの必須状態を再取得する。必須条件を満たさない場合はチェック結果を画面に反映し、起動を見送る。未適用更新の検索結果は前回の通知を維持する。

   ```csharp
   sysprep.exe /generalize /oobe /shutdown /unattend:"<生成した応答ファイルの絶対パス>"
   ```

   必須チェックの通過後に、USB 上のテンプレートを読み、`oobeSystem` の `LocalAccount` の名前とパスワードを設定する。Administrators グループ、PC 名の自動生成、地域設定、OOBE などの展開設定はテンプレートから引き継ぐ。

   応答ファイルは実行ファイルと同じドライブの `.sysprephelper/` に生成する。終了結果を取得できた場合は生成ファイルを削除し、削除に失敗した場合は手動削除先を表示する。起動時にも同じフォルダーのアプリ生成ファイルを掃除する。Windows Setup が Panther に保存したキャッシュは、以降の構成パスで使用される。

2. Sysprep失敗時

   [Fix Sysprep Appx errors.ps1](https://github.com/guyrleech/Microsoft/blob/master/Fix%20Sysprep%20Appx%20errors.ps1?utm_source=chatgpt.com) のログ解析処理をC#に移植する。
   - 起動直前の `setupact.log` と `setuperr.log` を基準に今回分を抽出する。
   - プロセス終了コードが 0 でも、今回分のログから Appx 不整合や Sysprep の実行・検証の明確な失敗（エラーレベルのログに含まれる失敗 HRESULT を含む）を検出した場合は失敗と判定する。終了コードが非 0 の場合も失敗と判定する。
   - 正規表現で原因パッケージの完全名を取得する。
   - 原因と対処内容をGUIに表示する。アプリ側で保存するログには時刻、処理名、エラーコード、特定したパッケージ完全名を記録する。
   - 終了結果を取得した場合は、GUI の実行ログを `logs/<RunId>/execution.log` に保存し、プロセス終了コードとログ内エラーコードを区別して記録する。

3. パッケージ削除ボタン

   担当者の確認後、C#からPowerShellを呼び出す。

   ```csharp
   Remove-AppxPackage -Package $packageFullName -AllUsers -ErrorAction Stop
   Remove-AppxProvisionedPackage -Online -PackageName $packageFullName -ErrorAction Stop
   ```

   各操作は、今回のログで特定し担当者が確認した完全名が、それぞれの一覧に存在する場合に行う。登録削除とプロビジョニング解除を個別に確認し、成功・失敗・対象なしを画面と履歴に表示する。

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
- Windows展開設定：`unattend.template.xml` と GUI の入力
- Appxパッケージ情報：修復時に必要に応じて取得

### 対応履歴

`history.json` に以下の情報を保存する。

- パッケージ名・完全名
- エラーコード・メッセージ。Sysprep の終了結果にはプロセス終了コード（`ProcessExitCode`）とログ内エラーコード（`ErrorCode`）を個別に記録する。
- 修復方法・実行結果
- Windowsビルド番号
- 発生日時

対応履歴は保守・調査目的で保存し、パッケージの削除判定には使用しない。
シャットダウンでアプリが終了結果を取得できない場合に備え、起動要求を先に記録し、処理中にも今回分の診断ログを保存する。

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
├─ unattend.template.xml
├─ history.json
└─ logs/
```

- インストール不要
- オフライン動作
- ドライブレター非依存
- 履歴・ログはUSB側に保存
- 生成した応答ファイルは USB 側の `.sysprephelper/` で管理
- 認証情報はログに出力しない

参考コードを転用する場合はMITライセンスに従う。

※配布構成はSingle-file形式を想定。
