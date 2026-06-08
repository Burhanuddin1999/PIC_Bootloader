using System.Text;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.IO.Ports;
using System.Management;
using Microsoft.Win32;
using System.IO;
using System.Threading.Tasks;
using System.Threading;

namespace Bootloader_PC
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private SerialPort? _serialPort;
        private const int BaudRate = 9600;
        private ManagementEventWatcher? _creationWatcher;
        private ManagementEventWatcher? _deletionWatcher;

        private List<byte> _hexBuffer = new();
        private int _sendIndex = 0;
        private bool _terminatorSent = false;
        private const int ChunkSize = 32;

        public MainWindow()
        {
            InitializeComponent();
            LoadComPorts();
            StartWmiWatcher();
        }

        private void LogStatus(string message)
        {
            Dispatcher.Invoke(() =>
            {
                StatusTextBox.AppendText($"{DateTime.Now:HH:mm:ss} - {message}\n");
                StatusTextBox.ScrollToEnd();
            });
        }

        private void LoadComPorts()
        {
            ComPortComboBox.Items.Clear();
            try
            {
                var list = EnumerateAllowedComPorts();
                if (list.Count > 0)
                {
                    foreach (var (port, desc) in list)
                    {
                        var item = new ComboBoxItem() { Content = $"{port} - {desc}", Tag = port };
                        ComPortComboBox.Items.Add(item);
                    }
                    ComPortComboBox.SelectedIndex = 0;
                    LogStatus("COM ports loaded (from registry enumeration).");
                }
                else
                {
                    LogStatus("No ports found via registry enumeration; falling back to SerialPort.GetPortNames().");
                    try
                    {
                        var names = SerialPort.GetPortNames();
                        foreach (var n in names)
                        {
                            var item = new ComboBoxItem() { Content = n, Tag = n };
                            ComPortComboBox.Items.Add(item);
                        }
                        if (ComPortComboBox.Items.Count > 0)
                        {
                            ComPortComboBox.SelectedIndex = 0;
                            LogStatus("COM ports loaded (fallback).\nIf you need friendly names, run the app with elevated privileges or check device manager.");
                        }
                        else
                        {
                            LogStatus("No COM ports detected by SerialPort.GetPortNames(). Ensure device is connected and drivers are installed.");
                        }
                    }
                    catch (Exception ex2)
                    {
                        LogStatus($"Fallback enumeration failed: {ex2.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                LogStatus($"Error enumerating COM ports: {ex.Message}");
            }
        }

        private List<(string port, string desc)> EnumerateAllowedComPorts()
        {
            var results = new List<(string, string)>();
            using (var enumKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Enum"))
            {
                if (enumKey == null) return results;
                foreach (var deviceClass in enumKey.GetSubKeyNames())
                {
                    using (var classKey = enumKey.OpenSubKey(deviceClass))
                    {
                        if (classKey == null) continue;
                        foreach (var instance in classKey.GetSubKeyNames())
                        {
                            using (var instanceKey = classKey.OpenSubKey(instance))
                            {
                                if (instanceKey == null) continue;
                                try
                                {
                                    var deviceDesc = instanceKey.GetValue("DeviceDesc") as string ?? instanceKey.GetValue("FriendlyName") as string ?? instance;
                                    using (var devParams = instanceKey.OpenSubKey("Device Parameters"))
                                    {
                                        var portName = devParams?.GetValue("PortName") as string;
                                        if (!string.IsNullOrEmpty(portName))
                                        {
                                            results.Add((portName, deviceDesc));
                                        }
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                }
            }
            return results;
        }

        private void RefreshPortsButton_Click(object sender, RoutedEventArgs e)
        {
            LoadComPorts();
            StartWmiWatcher();
        }

        private void ComPortComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var port = GetSelectedPortName();
            if (!string.IsNullOrEmpty(port))
                LogStatus($"Selected port: {port}");
        }

        private string? GetSelectedPortName()
        {
            if (ComPortComboBox.SelectedItem is ComboBoxItem cbi && cbi.Tag is string tag)
                return tag;
            if (ComPortComboBox.SelectedItem is string s)
                return s;
            return null;
        }

        private void StartWmiWatcher()
        {
            try
            {
                try { _creationWatcher?.Stop(); _creationWatcher?.Dispose(); } catch { }
                try { _deletionWatcher?.Stop(); _deletionWatcher?.Dispose(); } catch { }

                var creationQuery = new WqlEventQuery("SELECT * FROM __InstanceCreationEvent WITHIN 2 WHERE TargetInstance ISA 'Win32_PnPEntity'");
                _creationWatcher = new ManagementEventWatcher(creationQuery);
                _creationWatcher.EventArrived += (s, e) => Dispatcher.Invoke(() => { LogStatus("Device created event detected."); LoadComPorts(); });
                _creationWatcher.Start();

                var deletionQuery = new WqlEventQuery("SELECT * FROM __InstanceDeletionEvent WITHIN 2 WHERE TargetInstance ISA 'Win32_PnPEntity'");
                _deletionWatcher = new ManagementEventWatcher(deletionQuery);
                _deletionWatcher.EventArrived += (s, e) => Dispatcher.Invoke(() => { LogStatus("Device removed event detected."); LoadComPorts(); });
                _deletionWatcher.Start();
            }
            catch (Exception ex)
            {
                LogStatus($"Failed to start WMI watchers: {ex.Message}");
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            try
            {
                _creationWatcher?.Stop();
                _creationWatcher?.Dispose();
                _deletionWatcher?.Stop();
                _deletionWatcher?.Dispose();
            }
            catch { }
            base.OnClosed(e);
        }

        private void OpenPortButton_Click(object sender, RoutedEventArgs e)
        {
            if (_serialPort != null && _serialPort.IsOpen)
            {
                try { _serialPort.Close(); } catch { }
                if (_serialPort != null)
                    _serialPort.DataReceived -= SerialPort_DataReceived;
                _serialPort = null;
                OpenPortButton.Content = "Open Port";
                LogStatus("Port closed.");
                return;
            }

            var portName = GetSelectedPortName();
            if (string.IsNullOrEmpty(portName))
            {
                LogStatus("No COM port selected.");
                return;
            }

            try
            {
                _serialPort = new SerialPort(portName, BaudRate, Parity.None, 8, StopBits.One);
                _serialPort.ReadTimeout = 500;
                _serialPort.WriteTimeout = 500;
                _serialPort.DataReceived += SerialPort_DataReceived;
                _serialPort.Open();
                OpenPortButton.Content = "Close Port";
                LogStatus($"Opened {_serialPort.PortName} @ {BaudRate}.");
            }
            catch (Exception ex)
            {
                LogStatus($"Failed to open port {portName}: {ex.Message}");
                _serialPort = null;
            }
        }

        private void SerialPort_DataReceived(object? sender, SerialDataReceivedEventArgs e)
        {
            try
            {
                if (_serialPort == null) return;
                var data = _serialPort.ReadExisting();
                Dispatcher.Invoke(() =>
                {
                    MonitorTextBox.AppendText(data);
                    MonitorTextBox.ScrollToEnd();
                });

                foreach (var ch in data)
                {
                    if (ch == 'g')
                    {
                        Dispatcher.Invoke(() => SendNextChunk());
                    }
                }
            }
            catch (Exception ex)
            {
                LogStatus($"Error reading from serial: {ex.Message}");
            }
        }

        private void SendNextChunk()
        {
            if (_serialPort == null || !_serialPort.IsOpen)
            {
                LogStatus("Port not open.");
                return;
            }

            if (_sendIndex >= _hexBuffer.Count)
            {
                if (!_terminatorSent)
                {
                    LogStatus("All chunks sent. Sending terminating character ';' once.");
                    try
                    {
                        _serialPort.Write(new byte[] { (byte)';' }, 0, 1);
                        _terminatorSent = true;
                    }
                    catch (Exception ex)
                    {
                        LogStatus($"Error sending terminating character: {ex.Message}");
                    }
                    UploadProgressBar.Value = 100;
                }
                else
                {
                    LogStatus("Terminating character already sent; ignoring subsequent requests.");
                }
                return;
            }

            int remaining = _hexBuffer.Count - _sendIndex;
            int toSend = Math.Min(ChunkSize, remaining);
            var chunk = _hexBuffer.GetRange(_sendIndex, toSend);

            try
            {
                foreach (var b in chunk)
                {
                    _serialPort.Write(new byte[] { b }, 0, 1);
                }
                _sendIndex += toSend;
                UploadProgressBar.Value = (double)_sendIndex / _hexBuffer.Count * 100.0;
                var hexStr = string.Join(" ", chunk.Select(b => b.ToString("X2")));
                LogStatus($"Sent chunk: {toSend} bytes (total: {_sendIndex}/{_hexBuffer.Count}). Data: {hexStr}");
            }
            catch (Exception ex)
            {
                LogStatus($"Error sending chunk: {ex.Message}");
            }
        }

        private void SendTextButton_Click(object sender, RoutedEventArgs e)
        {
            if (_serialPort == null || !_serialPort.IsOpen)
            {
                LogStatus("Port not open.");
                return;
            }
            try
            {
                var text = SendTextBox.Text ?? string.Empty;
                _serialPort.Write(text);
                LogStatus($"Sent text: {text}");
            }
            catch (Exception ex)
            {
                LogStatus($"Error sending text: {ex.Message}");
            }
        }

        private async void UploadButton_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog();
            dlg.Filter = "HEX files (*.hex)|*.hex|All files (*.*)|*.*";
            dlg.Title = "Select HEX file to upload";
            if (dlg.ShowDialog() == true)
            {
                var path = dlg.FileName;
                LogStatus($"Selected file: {path}");
                try
                {
                    var lines = await ReadFirstLinesAsync(path, 50);
                    var hexContent = string.Join(Environment.NewLine, lines);
                    LogStatus($"File loaded with {lines.Length} lines. Use Send HEX to transmit.");
                }
                catch (Exception ex)
                {
                    LogStatus($"Error reading file: {ex.Message}");
                }

                UploadProgressBar.Value = 0;
                LogStatus("Starting upload...");
                for (int i = 1; i <= 100; i++)
                {
                    UploadProgressBar.Value = i;
                    if (i % 10 == 0)
                        LogStatus($"Upload {i}%");
                    await Task.Delay(35);
                }

                LogStatus("Upload completed.");
            }
        }

        private Task<string[]> ReadFirstLinesAsync(string path, int maxLines)
        {
            return Task.Run(() =>
            {
                var list = new List<string>();
                using (var sr = new StreamReader(path))
                {
                    string? line;
                    int count = 0;
                    while (count < maxLines && (line = sr.ReadLine()) != null)
                    {
                        list.Add(line);
                        count++;
                    }
                }
                return list.ToArray();
            });
        }

        private void SendHexButton_Click(object sender, RoutedEventArgs e)
        {
            if (_serialPort == null || !_serialPort.IsOpen)
            {
                LogStatus("Open the port before sending HEX data.");
                return;
            }

            var dlg = new OpenFileDialog();
            dlg.Filter = "HEX files (*.hex)|*.hex|All files (*.*)|*.*";
            dlg.Title = "Select HEX file to send";
            if (dlg.ShowDialog() != true)
                return;

            var path = dlg.FileName;
            LogStatus($"Loading HEX file: {path}");
            try
            {
                var lines = File.ReadAllLines(path);

                // Use HexParser to parse and fill gaps
                var wordStream = HexParser.ParseAndStreamWithGapFilling(lines, LogStatus);

                _hexBuffer.Clear();
                _hexBuffer.AddRange(wordStream.SelectMany(word => new[] { (byte)(word & 0xFF), (byte)((word >> 8) & 0xFF) }));
                _sendIndex = 0;
                _terminatorSent = false;

                if (_hexBuffer.Count == 0)
                {
                    LogStatus("No data parsed from HEX.");
                    return;
                }

                LogStatus($"Prepared {_hexBuffer.Count} bytes ({wordStream.Count} words). Waiting for 'g' signal from device...");
                UploadProgressBar.Value = 0;
            }
            catch (Exception ex)
            {
                LogStatus($"Error loading file: {ex.Message}");
            }
        }

        }
    }

