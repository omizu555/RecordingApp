#nullable enable
using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NAudio.MediaFoundation;

namespace RecordingApp
{
    /// <summary>
    /// 録音アプリのメインウィンドウ
    /// PC音声（WASAPI Loopback）とマイク音声を同時録音し、合成WAVファイルを生成する
    /// </summary>
    public partial class MainWindow : Window
    {
        // レベルメーター用キャプチャ
        private WasapiLoopbackCapture? pcLevelCapture; // PC音声レベル取得用
        private WaveInEvent? micLevelCapture; // マイク音声レベル取得用
        
        // 録音用キャプチャ
        private WasapiLoopbackCapture? pcRecordCapture; // PC音声録音用
        private WaveInEvent? micRecordCapture; // マイク音声録音用
        
        // ファイル書き込み用
        private WaveFileWriter? pcWriter; // PC音声ファイル書き込み用
        private WaveFileWriter? micWriter; // マイク音声ファイル書き込み用
        
        // UI・制御用
        private DispatcherTimer timer = new DispatcherTimer(); // 録音時間表示用タイマー
        private DateTime startTime; // 録音開始時刻
        private bool isRecording = false; // 録音中フラグ
        
        // ファイルパス
        private string? pcFilePath;  // PC音声ファイルパス
        private string? micFilePath; // マイク音声ファイルパス
        private string? mixFilePath; // 合成音声ファイルパス
        
        // 定数
        private const int SampleRate = 44100; // サンプリングレート（44.1kHz）
        private const int Channels = 1;       // チャンネル数（モノラル）
        private const int BufferSize = 4096;  // バッファサイズ

        /// <summary>
        /// メインウィンドウのコンストラクタ
        /// UI初期化とイベントハンドラの設定を行う
        /// </summary>
        public MainWindow()
        {
            InitializeComponent();
            
            // イベントハンドラの設定
            this.Loaded += MainWindow_Loaded;
            DeviceComboBox.SelectionChanged += DeviceComboBox_SelectionChanged;
            
            // タイマーの初期化（1秒間隔で録音時間を更新）
            timer.Interval = TimeSpan.FromSeconds(1);
            timer.Tick += Timer_Tick;
        }

        /// <summary>
        /// ウィンドウ読み込み完了時の処理
        /// デバイス一覧の読み込みとレベルメーターの開始を行う
        /// </summary>
        private void MainWindow_Loaded(object? sender, EventArgs e)
        {
            LoadDevices(); // 録音デバイス一覧を読み込み
            StartPcLevelMonitor(); // PC音声レベルメーター開始
            StartMicLevelMonitor(); // マイク音声レベルメーター開始
        }

        /// <summary>
        /// 録音デバイス一覧をComboBoxに読み込む
        /// </summary>
        private void LoadDevices()
        {
            DeviceComboBox.Items.Clear();
            
            // 利用可能な録音デバイスを列挙
            for (int i = 0; i < WaveIn.DeviceCount; i++)
            {
                var info = WaveIn.GetCapabilities(i);
                DeviceComboBox.Items.Add(info.ProductName);
            }
            
            // デバイスが見つかった場合は最初のデバイスを選択
            if (DeviceComboBox.Items.Count > 0)
                DeviceComboBox.SelectedIndex = 0;
        }

        /// <summary>
        /// デバイス選択変更時の処理
        /// 選択されたデバイスでマイクレベルメーターを再開始する
        /// </summary>
        private void DeviceComboBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            StartMicLevelMonitor();
        }

        #region PC音声レベルメーター関連

        /// <summary>
        /// PC音声レベルメーターを開始する
        /// WASAPI Loopbackを使用してシステム音声をキャプチャ
        /// </summary>
        private void StartPcLevelMonitor()
        {
            StopPcLevelMonitor(); // 既存のキャプチャを停止
            
            pcLevelCapture = new WasapiLoopbackCapture();
            pcLevelCapture.DataAvailable += PcLevelCapture_DataAvailable;
            pcLevelCapture.StartRecording();
        }

        /// <summary>
        /// PC音声レベルメーターを停止し、リソースを解放する
        /// </summary>
        private void StopPcLevelMonitor()
        {
            if (pcLevelCapture != null)
            {
                pcLevelCapture.DataAvailable -= PcLevelCapture_DataAvailable;
                try
                {
                    pcLevelCapture.StopRecording();
                    Thread.Sleep(50); // 録音停止を待つ
                }
                catch { }
                pcLevelCapture.Dispose();
                pcLevelCapture = null;
                PcLevelMeter.Value = 0; // レベルメーターをリセット
            }
        }

        /// <summary>
        /// PC音声データ受信時の処理
        /// 音声レベルを計算してプログレスバーに反映する
        /// </summary>
        private void PcLevelCapture_DataAvailable(object? sender, WaveInEventArgs e)
        {
            float max = 0;
            
            // 32bit floatサンプルから最大音量レベルを計算
            for (int index = 0; index < e.BytesRecorded; index += 4)
            {
                float sample = BitConverter.ToSingle(e.Buffer, index);
                float abs = Math.Abs(sample);
                if (abs > max) max = abs;
            }
            
            // UIスレッドでプログレスバーを更新
            Dispatcher.BeginInvoke(() => PcLevelMeter.Value = max);
        }

        #endregion

        #region マイク音声レベルメーター関連

        /// <summary>
        /// マイク音声レベルメーターを開始する
        /// 選択されたデバイスでWaveInEventを使用してキャプチャ
        /// </summary>
        private void StartMicLevelMonitor()
        {
            StopMicLevelMonitor(); // 既存のキャプチャを停止
            
            if (DeviceComboBox.SelectedIndex < 0) return; // デバイスが選択されていない場合は終了
            
            micLevelCapture = new WaveInEvent
            {
                DeviceNumber = DeviceComboBox.SelectedIndex,
                WaveFormat = new WaveFormat(SampleRate, Channels)
            };
            micLevelCapture.DataAvailable += MicLevelCapture_DataAvailable;
            micLevelCapture.StartRecording();
        }

        /// <summary>
        /// マイク音声レベルメーターを停止し、リソースを解放する
        /// </summary>
        private void StopMicLevelMonitor()
        {
            if (micLevelCapture != null)
            {
                micLevelCapture.DataAvailable -= MicLevelCapture_DataAvailable;
                try
                {
                    micLevelCapture.StopRecording();
                    Thread.Sleep(50); // 録音停止を待つ
                }
                catch { }
                micLevelCapture.Dispose();
                micLevelCapture = null;
                MicLevelMeter.Value = 0; // レベルメーターをリセット
            }
        }

        /// <summary>
        /// マイク音声データ受信時の処理
        /// 音声レベルを計算してプログレスバーに反映する
        /// </summary>
        private void MicLevelCapture_DataAvailable(object? sender, WaveInEventArgs e)
        {
            float max = 0;
            
            // 16bit PCMサンプルから最大音量レベルを計算
            for (int index = 0; index < e.BytesRecorded; index += 2)
            {
                short sample = (short)((e.Buffer[index + 1] << 8) | e.Buffer[index]);
                float sample32 = sample / 32768f;
                if (sample32 < 0) sample32 = -sample32;
                if (sample32 > max) max = sample32;
            }
            
            // UIスレッドでプログレスバーを更新
            Dispatcher.BeginInvoke(() => MicLevelMeter.Value = max);
        }

        #endregion

        #region 録音制御

        /// <summary>
        /// 録音開始ボタンクリック時の処理
        /// PC音声・マイク音声の録音を開始し、ファイルへの保存を開始する
        /// </summary>
        private void StartButton_Click(object? sender, RoutedEventArgs e)
        {
            if (isRecording) return; // 既に録音中の場合は何もしない
            
            isRecording = true;
            string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            
            // 実行ファイルの場所を取得（SingleFile対応）
            string exeDir = "";
            try
            {
                var mainModule = System.Diagnostics.Process.GetCurrentProcess().MainModule;
                if (mainModule?.FileName != null)
                {
                    exeDir = Path.GetDirectoryName(mainModule.FileName) ?? "";
                }
            }
            catch { }
            
            // MainModuleが取得できない場合のフォールバック処理
            if (string.IsNullOrEmpty(exeDir))
            {
                exeDir = Environment.ProcessPath != null ? Path.GetDirectoryName(Environment.ProcessPath) ?? "" : "";
            }
            if (string.IsNullOrEmpty(exeDir))
            {
                exeDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "";
            }
            if (string.IsNullOrEmpty(exeDir))
            {
                exeDir = AppDomain.CurrentDomain.BaseDirectory;
            }
            
            // 保存ファイルパスを生成
            pcFilePath = Path.Combine(exeDir, $"pc_{timestamp}.wav");
            micFilePath = Path.Combine(exeDir, $"mic_{timestamp}.wav");
            mixFilePath = Path.Combine(exeDir, $"mix_{timestamp}.wav");
            
            try
            {
                // PC音声録音の開始（チェックボックスがONの場合）
                if (PcCheckBox.IsChecked == true)
                {
                    pcRecordCapture = new WasapiLoopbackCapture();
                    pcRecordCapture.DataAvailable += PcRecordCapture_DataAvailable;
                    pcRecordCapture.StartRecording();
                    pcWriter = new WaveFileWriter(pcFilePath, pcRecordCapture.WaveFormat);
                }
                
                // マイク音声録音の開始（チェックボックスがONの場合）
                if (MicCheckBox.IsChecked == true)
                {
                    micRecordCapture = new WaveInEvent
                    {
                        DeviceNumber = DeviceComboBox.SelectedIndex,
                        WaveFormat = new WaveFormat(SampleRate, Channels)
                    };
                    micRecordCapture.DataAvailable += MicRecordCapture_DataAvailable;
                    micRecordCapture.StartRecording();
                    micWriter = new WaveFileWriter(micFilePath, new WaveFormat(SampleRate, Channels));
                }
                
                // 録音開始時刻を記録し、タイマーを開始
                startTime = DateTime.Now;
                timer.Start();
                
                // UI状態を更新
                StartButton.IsEnabled = false;
                StopButton.IsEnabled = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"録音開始時にエラー: {ex.Message}");
                ReleaseRecordingResources(); // エラー時はリソースを解放
            }
        }

        /// <summary>
        /// 録音停止ボタンクリック時の処理
        /// 録音を停止し、録音ファイルを合成して最終ファイルを生成する
        /// </summary>
        private void StopButton_Click(object? sender, RoutedEventArgs e)
        {
            if (!isRecording) return; // 録音中でない場合は何もしない
            
            timer.Stop(); // タイマーを停止
            isRecording = false;
            ReleaseRecordingResources(); // 録音リソースを解放
            
            // UI状態を更新
            StartButton.IsEnabled = true;
            StopButton.IsEnabled = false;
            
            try
            {
                // 録音ファイルを合成
                MixWavFiles(
                    PcCheckBox.IsChecked == true ? pcFilePath : null,
                    MicCheckBox.IsChecked == true ? micFilePath : null,
                    mixFilePath!);
                MessageBox.Show($"録音ファイルを合成しました:\n{mixFilePath}");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"合成時にエラー: {ex.Message}");
            }
        }

        /// <summary>
        /// 録音用リソースを解放する
        /// キャプチャとファイルライターを安全に停止・破棄する
        /// </summary>
        private void ReleaseRecordingResources()
        {
            // PC音声録音キャプチャの解放
            if (pcRecordCapture != null)
            {
                pcRecordCapture.DataAvailable -= PcRecordCapture_DataAvailable;
                try
                {
                    pcRecordCapture.StopRecording();
                    Thread.Sleep(50); // 停止を待つ
                }
                catch { }
                pcRecordCapture.Dispose();
                pcRecordCapture = null;
            }
            
            // マイク音声録音キャプチャの解放
            if (micRecordCapture != null)
            {
                micRecordCapture.DataAvailable -= MicRecordCapture_DataAvailable;
                try
                {
                    micRecordCapture.StopRecording();
                    Thread.Sleep(50); // 停止を待つ
                }
                catch { }
                micRecordCapture.Dispose();
                micRecordCapture = null;
            }
            
            // ファイルライターの解放
            pcWriter?.Dispose();
            pcWriter = null;
            micWriter?.Dispose();
            micWriter = null;
        }

        #endregion

        #region 録音データ処理

        /// <summary>
        /// PC音声録音データ受信時の処理
        /// 受信したバッファをそのままwavファイルに書き込む
        /// </summary>
        private void PcRecordCapture_DataAvailable(object? sender, WaveInEventArgs e)
        {
            pcWriter?.Write(e.Buffer, 0, e.BytesRecorded);
        }

        /// <summary>
        /// マイク音声録音データ受信時の処理
        /// 受信したバッファをそのままwavファイルに書き込む
        /// </summary>
        private void MicRecordCapture_DataAvailable(object? sender, WaveInEventArgs e)
        {
            micWriter?.Write(e.Buffer, 0, e.BytesRecorded);
        }

        #endregion

        #region ファイル合成処理

        /// <summary>
        /// PC音声とマイク音声のWAVファイルを合成する
        /// MediaFoundationResamplerで44.1kHz/モノラルに統一してから合成
        /// </summary>
        /// <param name="pcPath">PC音声ファイルパス（nullの場合は無音として扱う）</param>
        /// <param name="micPath">マイク音声ファイルパス（nullの場合は無音として扱う）</param>
        /// <param name="outPath">出力ファイルパス</param>
        private void MixWavFiles(string? pcPath, string? micPath, string outPath)
        {
            var format = new WaveFormat(SampleRate, Channels);
            using var writer = new WaveFileWriter(outPath, format);

            ISampleProvider? pcProvider = null;
            ISampleProvider? micProvider = null;

            // PC音声ファイルの読み込みとリサンプリング
            if (!string.IsNullOrEmpty(pcPath) && File.Exists(pcPath))
            {
                var pcReader = new AudioFileReader(pcPath);
                var resampled = new MediaFoundationResampler(pcReader, format) { ResamplerQuality = 60 };
                pcProvider = resampled.ToSampleProvider();
            }
            
            // マイク音声ファイルの読み込みとリサンプリング
            if (!string.IsNullOrEmpty(micPath) && File.Exists(micPath))
            {
                var micReader = new AudioFileReader(micPath);
                var resampled = new MediaFoundationResampler(micReader, format) { ResamplerQuality = 60 };
                micProvider = resampled.ToSampleProvider();
            }

            // バッファを準備
            float[] pcBuffer = new float[BufferSize];
            float[] micBuffer = new float[BufferSize];
            float[] mixBuffer = new float[BufferSize];

            // サンプル単位で合成処理
            while (true)
            {
                int pcRead = pcProvider != null ? pcProvider.Read(pcBuffer, 0, BufferSize) : 0;
                int micRead = micProvider != null ? micProvider.Read(micBuffer, 0, BufferSize) : 0;
                
                // 両方のファイルが終了した場合は処理終了
                if (pcRead == 0 && micRead == 0) break;
                
                int maxRead = Math.Max(pcRead, micRead);
                
                // サンプル単位で加算合成（クリッピング処理付き）
                for (int i = 0; i < maxRead; i++)
                {
                    float pc = i < pcRead ? pcBuffer[i] : 0f;
                    float mic = i < micRead ? micBuffer[i] : 0f;
                    float mixed = pc + mic;
                    
                    // クリッピング処理（-1.0〜1.0の範囲に制限）
                    if (mixed > 1f) mixed = 1f;
                    if (mixed < -1f) mixed = -1f;
                    
                    mixBuffer[i] = mixed;
                }
                
                // 合成結果をファイルに書き込み
                writer.WriteSamples(mixBuffer, 0, maxRead);
            }
        }

        #endregion

        #region UI更新処理

        /// <summary>
        /// タイマーティック時の処理
        /// 録音開始からの経過時間を表示する
        /// </summary>
        private void Timer_Tick(object? sender, EventArgs e)
        {
            var elapsed = DateTime.Now - startTime;
            TimeText.Text = elapsed.ToString(@"hh\:mm\:ss");
        }

        #endregion

        #region ウィンドウ終了処理

        /// <summary>
        /// ウィンドウ終了時の処理
        /// 全てのリソースを安全に解放し、アプリケーションを終了する
        /// </summary>
        protected override void OnClosed(EventArgs e)
        {
            System.Diagnostics.Debug.WriteLine("OnClosed開始");
            
            // タイマー停止
            timer?.Stop();
            
            // 全イベントハンドラ解除
            this.Loaded -= MainWindow_Loaded;
            DeviceComboBox.SelectionChanged -= DeviceComboBox_SelectionChanged;
            if (timer != null)
            {
                timer.Tick -= Timer_Tick;
            }
            
            // NAudioリソース解放
            StopPcLevelMonitor();
            StopMicLevelMonitor();
            ReleaseRecordingResources();
            
            System.Diagnostics.Debug.WriteLine("OnClosed完了");
            
            base.OnClosed(e);
            
            // アプリケーション強制終了
            Application.Current.Shutdown();
        }

        #endregion
    }
}