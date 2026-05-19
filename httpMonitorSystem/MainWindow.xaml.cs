using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace HttpMonitor
{
    public partial class MainWindow : Window
    {
        private HttpListener? _listener;
        private bool _isRunning;
        private int _getCount;
        private int _postCount;
        private ObservableCollection<string> _allLogs;
        private Dictionary<DateTime, int> _requestsPerMinute;

        public MainWindow()
        {
            InitializeComponent();
            _allLogs = new ObservableCollection<string>();
            _requestsPerMinute = new Dictionary<DateTime, int>();
            LogListBox.ItemsSource = _allLogs;
        }

        private void AddLog(string message)
        {
            Dispatcher.Invoke(() =>
            {
                _allLogs.Add($"[{DateTime.Now:HH:mm:ss}] {message}");
                LogListBox.ScrollIntoView(_allLogs[_allLogs.Count - 1]);
            });
        }

        private void AddToChart()
        {
            Dispatcher.Invoke(() =>
            {
                ChartListBox.Items.Clear();
                
                var lastMinutes = _requestsPerMinute
                    .OrderByDescending(x => x.Key)
                    .Take(10)
                    .Reverse();
                
                foreach (var item in lastMinutes)
                {
                    int count = item.Value;
                    string bar = new string('█', Math.Min(count, 40));
                    ChartListBox.Items.Add($"{item.Key:HH:mm} | {bar} {count}");
                }
            });
        }

        private void RecordRequest()
        {
            DateTime now = DateTime.Now;
            DateTime minute = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0);
            
            if (!_requestsPerMinute.ContainsKey(minute))
                _requestsPerMinute[minute] = 0;
            
            _requestsPerMinute[minute]++;
            AddToChart();
        }

        private async void StartServerButton_Click(object sender, RoutedEventArgs e)
        {
            if (!int.TryParse(PortTextBox.Text, out int port))
            {
                MessageBox.Show("Введите корректный порт");
                return;
            }

            try
            {
                _listener = new HttpListener();
                _listener.Prefixes.Add($"http://localhost:{port}/");
                _listener.Start();
                _isRunning = true;

                StartServerButton.IsEnabled = false;
                StopServerButton.IsEnabled = true;

                AddLog($"Сервер запущен на порту {port}");
                
                _ = Task.Run(ListenAsync);
            }
            catch (Exception ex)
            {
                AddLog($"Ошибка: {ex.Message}");
                MessageBox.Show($"Ошибка: {ex.Message}");
            }
        }

        private void StopServerButton_Click(object sender, RoutedEventArgs e)
        {
            _isRunning = false;
            _listener?.Stop();
            StartServerButton.IsEnabled = true;
            StopServerButton.IsEnabled = false;
            AddLog("Сервер остановлен");
        }

        private async Task ListenAsync()
        {
            while (_isRunning && _listener != null)
            {
                try
                {
                    var context = await _listener.GetContextAsync();
                    _ = Task.Run(() => ProcessRequestAsync(context));
                }
                catch { }
            }
        }

        private async Task ProcessRequestAsync(HttpListenerContext context)
        {
            var request = context.Request;
            var response = context.Response;

            RecordRequest();
            AddLog($"{request.HttpMethod} {request.Url?.LocalPath}");

            if (request.HttpMethod == "GET")
            {
                _getCount++;
                string json = $"{{\"getCount\":{_getCount},\"postCount\":{_postCount}}}";
                byte[] buffer = Encoding.UTF8.GetBytes(json);
                response.ContentType = "application/json";
                await response.OutputStream.WriteAsync(buffer, 0, buffer.Length);
                
                Dispatcher.Invoke(() => GetCountText.Text = $"GET: {_getCount}");
            }
            else if (request.HttpMethod == "POST")
            {
                _postCount++;
                using var reader = new StreamReader(request.InputStream);
                string body = await reader.ReadToEndAsync();
                AddLog($"POST данные: {body}");
                
                string id = Guid.NewGuid().ToString();
                string json = $"{{\"id\":\"{id}\",\"status\":\"ok\"}}";
                byte[] buffer = Encoding.UTF8.GetBytes(json);
                response.ContentType = "application/json";
                await response.OutputStream.WriteAsync(buffer, 0, buffer.Length);
                
                Dispatcher.Invoke(() => PostCountText.Text = $"POST: {_postCount}");
            }

            response.OutputStream.Close();
        }

        private async void SendRequestButton_Click(object sender, RoutedEventArgs e)
        {
            string url = ClientUrlTextBox.Text;
            string method = (MethodComboBox.SelectedItem as ComboBoxItem)?.Content.ToString() ?? "GET";

            try
            {
                using var client = new HttpClient();
                HttpResponseMessage response;
                
                if (method == "GET")
                {
                    response = await client.GetAsync(url);
                }
                else
                {
                    var content = new StringContent(RequestBodyTextBox.Text, Encoding.UTF8, "application/json");
                    response = await client.PostAsync(url, content);
                }
                
                string result = await response.Content.ReadAsStringAsync();
                ResponseTextBox.Text = $"Статус: {(int)response.StatusCode}\n\n{result}";
                AddLog($"Клиент {method} -> {(int)response.StatusCode}");
            }
            catch (Exception ex)
            {
                ResponseTextBox.Text = $"Ошибка: {ex.Message}";
                AddLog($"Ошибка клиента: {ex.Message}");
            }
        }

        private void LogFilterComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            string filter = (LogFilterComboBox.SelectedItem as ComboBoxItem)?.Content.ToString() ?? "Все";
            
            Dispatcher.Invoke(() =>
            {
                if (filter == "Все")
                {
                    var allLogs = new ObservableCollection<string>();
                    foreach (var log in _allLogs)
                        allLogs.Add(log);
                    LogListBox.ItemsSource = allLogs;
                }
                else
                {
                    var filtered = new ObservableCollection<string>();
                    foreach (var log in _allLogs)
                    {
                        if (log.Contains($" {filter} "))
                            filtered.Add(log);
                    }
                    LogListBox.ItemsSource = filtered;
                }
            });
        }

        private void SaveLogsButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string fileName = $"logs_{DateTime.Now:yyyyMMdd_HHmmss}.txt";
                File.WriteAllLines(fileName, _allLogs);
                MessageBox.Show($"Логи сохранены: {Path.GetFullPath(fileName)}");
                AddLog($"Логи сохранены в {fileName}");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка: {ex.Message}");
            }
        }
    }
}