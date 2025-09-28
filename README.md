# 録音アプリ (RecordingApp)

## 概要

本アプリは、PCの再生音（WASAPI Loopback）とマイク音声を同時に録音し、
それぞれのWAVファイルとして保存、さらに両者を合成したWAVファイルも自動生成するWPFアプリです。

- .NET 8 / WPF 対応
- NAudioライブラリ利用
- PC音声・マイク音声の録音ON/OFF切替可能
- レベルメーター表示
- 録音時間表示

## 主な機能

- PC音声（WASAPI Loopback）録音
- マイク音声（選択デバイス）録音
- 2つの音声を合成したWAVファイル自動生成
- 録音ON/OFFのチェックボックス
- レベルメーター（PC音声・マイク音声）
- 録音時間表示

## 使い方

1. アプリを起動
2. 必要に応じてマイクデバイスを選択
3. 「PC音声を録音する」「マイク音声を録音する」をチェック/解除
4. 「録音開始」ボタンで録音開始
5. 「録音停止」ボタンで録音停止
6. 録音停止後、`pc_yyyyMMdd_HHmmss.wav`（PC音声）、`mic_yyyyMMdd_HHmmss.wav`（マイク）、`mix_yyyyMMdd_HHmmss.wav`（合成）の3ファイルがアプリ実行ディレクトリに保存されます

## 技術ポイント

- PC音声はWASAPI Loopbackでキャプチャし、キャプチャWaveFormatのまま保存
- 合成時はMediaFoundationResamplerで明示的に44.1kHz/モノラル/16bitにリサンプリング・モノラル化してから合成
- null許容参照型対応、例外処理、リソース解放の一元化などC# 8.0以降のベストプラクティスを反映

## 必要なライブラリ

- [NAudio](https://github.com/naudio/NAudio)

NuGetでインストールしてください。

```
dotnet add package NAudio
```

## 注意事項

- PC音声録音はWASAPI Loopback対応デバイスが必要です
- 合成ファイルは44.1kHz/モノラル/16bitで出力されます
- .NET 8以降で動作確認済み

## ライセンス

MIT License

## ビルド & 実行

リリースビルドを作成し、実行可能ファイルを生成します。

```
dotnet publish -c Release
