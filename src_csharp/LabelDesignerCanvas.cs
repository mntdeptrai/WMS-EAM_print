using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms.Integration;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace WmsNative
{
    public class LabelDesignerCanvas : System.Windows.Forms.Panel
    {
        private readonly ElementHost _host;
        private readonly Grid _viewport;
        private readonly Canvas _scene;
        private readonly Canvas _paperCanvas;
        private readonly Border _paperBorder;
        private readonly TextBlock _statusText;

        private LabelTemplate _template;
        private Dictionary<string, string> _previewRecord;
        private int _previewIndex;
        private LabelElement _selected;

        private bool _dragging;
        private int _resizeMode;
        private bool _dragDirty;
        private Point _dragStart;
        private double _origX;
        private double _origY;
        private double _origW;
        private double _origH;
        private double _pxPerMm = 6.0;
        private double _paperLeft;
        private double _paperTop;

        private UIElement _selectedVisual;
        private Rectangle _selBox;
        private Rectangle _handleSE;
        private Rectangle _handleS;
        private Rectangle _handleE;
        private Rectangle _handleW;

        private static readonly Dictionary<string, BitmapImage> ImageCache = new Dictionary<string, BitmapImage>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, bool[,]> QrMatrixCache = new Dictionary<string, bool[,]>(StringComparer.Ordinal);
        private static readonly SolidColorBrush GridBrush = CreateFrozenBrush(236, 240, 245);
        private static readonly SolidColorBrush GuideBrush = CreateFrozenBrush(65, 100, 116, 139);
        private static readonly SolidColorBrush AccentBrush = CreateFrozenBrush(Theme.Accent.R, Theme.Accent.G, Theme.Accent.B);
        private static readonly DoubleCollection SelDash = CreateFrozenDash(4, 2);
        private static readonly DoubleCollection GuideDash = CreateFrozenDash(2, 2);

        private static SolidColorBrush CreateFrozenBrush(byte r, byte g, byte b)
        {
            var br = new SolidColorBrush(Color.FromRgb(r, g, b));
            br.Freeze();
            return br;
        }

        private static SolidColorBrush CreateFrozenBrush(byte a, byte r, byte g, byte b)
        {
            var br = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }

        private static DoubleCollection CreateFrozenDash(double a, double b)
        {
            var dc = new DoubleCollection { a, b };
            dc.Freeze();
            return dc;
        }

        public event EventHandler SelectedElementChanged;
        public event EventHandler TemplateChanged;

        public LabelDesignerCanvas()
        {
            BackColor = System.Drawing.Color.FromArgb(241, 245, 249);

            _viewport = new Grid
            {
                Background = new SolidColorBrush(Color.FromRgb(241, 245, 249)),
                Focusable = true,
                ClipToBounds = true
            };

            _scene = new Canvas
            {
                Background = Brushes.Transparent,
                IsHitTestVisible = true
            };

            _paperCanvas = new Canvas
            {
                Background = Brushes.White,
                ClipToBounds = true
            };

            _paperBorder = new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                BorderThickness = new Thickness(1),
                Child = _paperCanvas
            };

            _statusText = new TextBlock
            {
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                IsHitTestVisible = false
            };

            _scene.Children.Add(_paperBorder);
            _scene.Children.Add(_statusText);
            _viewport.Children.Add(_scene);

            _viewport.SizeChanged += delegate { RebuildVisuals(); };
            _viewport.MouseLeftButtonDown += OnWpfMouseDown;
            _viewport.MouseMove += OnWpfMouseMove;
            _viewport.MouseLeftButtonUp += OnWpfMouseUp;
            _viewport.KeyDown += OnWpfKeyDown;

            _host = new ElementHost
            {
                Dock = System.Windows.Forms.DockStyle.Fill,
                Child = _viewport
            };
            Controls.Add(_host);
        }

        public LabelTemplate Template
        {
            get { return _template; }
            set
            {
                _template = value;
                _selected = null;
                RebuildVisuals();
                RaiseSelectedChanged();
            }
        }

        public LabelElement SelectedElement
        {
            get { return _selected; }
            set
            {
                if (_selected != value)
                {
                    _selected = value;
                    RebuildVisuals();
                    RaiseSelectedChanged();
                }
            }
        }

        public void SetPreviewRecord(Dictionary<string, string> record, int index)
        {
            _previewRecord = record;
            _previewIndex = index;
            RebuildVisuals();
        }

        public void RefreshCanvas()
        {
            RebuildVisuals();
        }

        private void ComputeLayout()
        {
            if (_template == null) return;
            double vw = Math.Max(120.0, _viewport.ActualWidth);
            double vh = Math.Max(100.0, _viewport.ActualHeight);
            double availW = Math.Max(60.0, vw - 48.0);
            double availH = Math.Max(60.0, vh - 56.0);

            double sx = availW / Math.Max(10.0, _template.WidthMm);
            double sy = availH / Math.Max(10.0, _template.HeightMm);
            _pxPerMm = Math.Min(sx, sy);
            if (_pxPerMm > 14.0) _pxPerMm = 14.0;
            if (_pxPerMm < 1.5) _pxPerMm = 1.5;

            double pw = _template.WidthMm * _pxPerMm;
            double ph = _template.HeightMm * _pxPerMm;
            _paperLeft = (vw - pw) / 2.0;
            _paperTop = 18.0 + (availH - ph) / 2.0;

            _paperBorder.Width = pw + 2.0;
            _paperBorder.Height = ph + 2.0;
            _paperCanvas.Width = pw;
            _paperCanvas.Height = ph;
            Canvas.SetLeft(_paperBorder, _paperLeft);
            Canvas.SetTop(_paperBorder, _paperTop);

            Canvas.SetLeft(_statusText, _paperLeft);
            Canvas.SetTop(_statusText, _paperTop + ph + 10.0);
        }

        private void RebuildVisuals()
        {
            _selectedVisual = null;
            _selBox = null;
            _handleSE = null;
            _handleS = null;
            _handleE = null;
            _handleW = null;
            _paperCanvas.Children.Clear();
            if (_template == null)
            {
                _statusText.Text = "";
                return;
            }
            if (_viewport.ActualWidth < 10.0 || _viewport.ActualHeight < 10.0)
            {
                return;
            }

            ComputeLayout();

            var gridGeo = new StreamGeometry();
            using (var ctx = gridGeo.Open())
            {
                for (double mm = 5.0; mm < _template.WidthMm; mm += 5.0)
                {
                    double x = mm * _pxPerMm;
                    ctx.BeginFigure(new Point(x, 0), false, false);
                    ctx.LineTo(new Point(x, _paperCanvas.Height), true, false);
                }
                for (double mm = 5.0; mm < _template.HeightMm; mm += 5.0)
                {
                    double y = mm * _pxPerMm;
                    ctx.BeginFigure(new Point(0, y), false, false);
                    ctx.LineTo(new Point(_paperCanvas.Width, y), true, false);
                }
            }
            gridGeo.Freeze();
            _paperCanvas.Children.Add(new System.Windows.Shapes.Path
            {
                Data = gridGeo,
                Stroke = GridBrush,
                StrokeThickness = 1,
                IsHitTestVisible = false
            });

            if (_template.Elements != null)
            {
                for (int i = 0; i < _template.Elements.Count; i++)
                {
                    AddElementVisual(_template.Elements[i]);
                }
            }

            string info = string.Format("WPF Vector  |  {0:0.#} × {1:0.#} mm  |  Core: {2}", _template.WidthMm, _template.HeightMm, SafeRustVersion());
            if (_template.Rfid != null && _template.Rfid.Enabled)
            {
                info += "  |  RFID: " + _template.Rfid.MemoryBank + " (" + _template.Rfid.PayloadEncoding + ")";
            }
            _statusText.Text = info;
        }

        private void AddElementVisual(LabelElement el)
        {
            double x = el.X * _pxPerMm;
            double y = el.Y * _pxPerMm;
            double w = Math.Max(4.0, el.Width * _pxPerMm);
            double h = Math.Max(4.0, el.Height * _pxPerMm);

            string resolved = TemplateResolver.Resolve(el.Text, _previewRecord, _previewIndex);
            if (string.IsNullOrEmpty(resolved) && !string.IsNullOrEmpty(el.Text))
            {
                resolved = el.Text;
            }

            string kind = (el.Kind ?? "Text").Trim();
            UIElement content = null;

            if (string.Equals(kind, "Text", StringComparison.OrdinalIgnoreCase))
            {
                double fontPx = (el.FontSize > 2f ? el.FontSize : 8.5f) * (_pxPerMm * 25.4 / 72.0);
                var tb = new TextBlock
                {
                    Text = resolved,
                    Width = w,
                    Height = h,
                    FontFamily = new FontFamily(string.IsNullOrEmpty(el.FontFamily) ? "Arial" : el.FontFamily),
                    FontSize = Math.Max(5.0, fontPx),
                    FontWeight = el.Bold ? FontWeights.Bold : FontWeights.Normal,
                    FontStyle = el.Italic ? FontStyles.Italic : FontStyles.Normal,
                    TextDecorations = el.Underline ? TextDecorations.Underline : null,
                    TextWrapping = el.WrapText ? TextWrapping.Wrap : TextWrapping.NoWrap,
                    Foreground = Brushes.Black,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center
                };
                if (string.Equals(el.Align, "Center", StringComparison.OrdinalIgnoreCase)) tb.TextAlignment = TextAlignment.Center;
                else if (string.Equals(el.Align, "Right", StringComparison.OrdinalIgnoreCase)) tb.TextAlignment = TextAlignment.Right;
                else tb.TextAlignment = TextAlignment.Left;

                var box = new Grid { Width = w, Height = h };
                box.Children.Add(tb);
                content = box;
            }
            else if (string.Equals(kind, "Barcode", StringComparison.OrdinalIgnoreCase))
            {
                content = BuildVectorBarcode(el, resolved, w, h);
            }
            else if (string.Equals(kind, "QrCode", StringComparison.OrdinalIgnoreCase))
            {
                content = BuildVectorQr(resolved, w, h);
            }
            else if (string.Equals(kind, "Image", StringComparison.OrdinalIgnoreCase))
            {
                content = BuildWpfImage(el, w, h);
            }
            else if (string.Equals(kind, "Rect", StringComparison.OrdinalIgnoreCase))
            {
                double stroke = Math.Max(1.0, (el.BorderWidth > 0 ? el.BorderWidth : 0.4) * _pxPerMm);
                content = new Rectangle
                {
                    Width = w,
                    Height = h,
                    Stroke = Brushes.Black,
                    StrokeThickness = stroke,
                    Fill = Brushes.Transparent
                };
            }
            else if (string.Equals(kind, "Line", StringComparison.OrdinalIgnoreCase))
            {
                double stroke = Math.Max(1.0, (el.BorderWidth > 0 ? el.BorderWidth : 0.4) * _pxPerMm);
                var g = new Canvas { Width = w, Height = h };
                g.Children.Add(new Line
                {
                    X1 = 0, Y1 = h / 2.0, X2 = w, Y2 = h / 2.0,
                    Stroke = Brushes.Black, StrokeThickness = stroke
                });
                content = g;
            }

            if (content != null)
            {
                content.IsHitTestVisible = false;
                Canvas.SetLeft(content, x);
                Canvas.SetTop(content, y);
                _paperCanvas.Children.Add(content);
            }

            if (el == _selected)
            {
                _selectedVisual = content;
                _selBox = new Rectangle
                {
                    Width = w,
                    Height = h,
                    Stroke = AccentBrush,
                    StrokeThickness = 1.6,
                    StrokeDashArray = SelDash,
                    Fill = Brushes.Transparent,
                    IsHitTestVisible = false
                };
                Canvas.SetLeft(_selBox, x);
                Canvas.SetTop(_selBox, y);
                _paperCanvas.Children.Add(_selBox);

                double visR = Math.Min(x + w, _paperCanvas.Width - 4.5);
                double visB = Math.Min(y + h, _paperCanvas.Height - 4.5);
                double midX = x + Math.Max(4.0, (visR - x) / 2.0);
                double midY = y + Math.Max(4.0, (visB - y) / 2.0);

                _handleSE = AddResizeHandle(AccentBrush, visR, visB);
                _handleS = AddResizeHandle(AccentBrush, midX, visB);
                _handleE = AddResizeHandle(AccentBrush, visR, midY);
                _handleW = AddResizeHandle(AccentBrush, Math.Max(4.5, x), midY);
            }
            else
            {
                var guide = new Rectangle
                {
                    Width = w,
                    Height = h,
                    Stroke = GuideBrush,
                    StrokeThickness = 0.8,
                    StrokeDashArray = GuideDash,
                    Fill = Brushes.Transparent,
                    IsHitTestVisible = false
                };
                Canvas.SetLeft(guide, x);
                Canvas.SetTop(guide, y);
                _paperCanvas.Children.Add(guide);
            }
        }

        private UIElement BuildVectorBarcode(LabelElement el, string text, double w, double h)
        {
            var container = new Canvas { Width = w, Height = h };
            bool[] modules = Code128Encoder.Encode(text);
            if (modules.Length == 0) return container;

            double hriH = 0;
            double fontPx = 0;
            if (el.ShowHri)
            {
                fontPx = (el.FontSize > 2f ? el.FontSize : 7f) * (_pxPerMm * 25.4 / 72.0);
                hriH = Math.Min(h * 0.35, fontPx * 1.35);
            }
            double barH = Math.Max(4.0, h - hriH);
            double modW = w / modules.Length;

            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                int i = 0;
                while (i < modules.Length)
                {
                    if (!modules[i]) { i++; continue; }
                    int start = i;
                    while (i < modules.Length && modules[i]) i++;
                    double x0 = start * modW;
                    double x1 = x0 + Math.Max(0.8, (i - start) * modW);
                    ctx.BeginFigure(new Point(x0, 0), true, true);
                    ctx.LineTo(new Point(x1, 0), false, false);
                    ctx.LineTo(new Point(x1, barH), false, false);
                    ctx.LineTo(new Point(x0, barH), false, false);
                }
            }
            geo.Freeze();
            container.Children.Add(new System.Windows.Shapes.Path { Data = geo, Fill = Brushes.Black, SnapsToDevicePixels = true });

            if (el.ShowHri && hriH > 2.0)
            {
                var hri = new TextBlock
                {
                    Text = text,
                    Width = w,
                    Height = hriH,
                    FontFamily = new FontFamily(string.IsNullOrEmpty(el.FontFamily) ? "Arial" : el.FontFamily),
                    FontSize = Math.Max(5.0, fontPx),
                    FontWeight = el.Bold ? FontWeights.Bold : FontWeights.Normal,
                    FontStyle = el.Italic ? FontStyles.Italic : FontStyles.Normal,
                    TextAlignment = TextAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Foreground = Brushes.Black
                };
                Canvas.SetLeft(hri, 0);
                Canvas.SetTop(hri, barH);
                container.Children.Add(hri);
            }
            return container;
        }

        private UIElement BuildVectorQr(string text, double w, double h)
        {
            var container = new Canvas { Width = w, Height = h };
            if (string.IsNullOrEmpty(text)) return container;
            try
            {
                bool[,] matrix;
                if (!QrMatrixCache.TryGetValue(text, out matrix))
                {
                    matrix = QrCodeRenderer.EncodeMatrix(text);
                    if (matrix != null)
                    {
                        if (QrMatrixCache.Count > 64) QrMatrixCache.Clear();
                        QrMatrixCache[text] = matrix;
                    }
                }
                if (matrix == null) return container;
                int size = matrix.GetLength(0);
                double side = Math.Min(w, h);
                double ox = (w - side) / 2.0;
                double oy = (h - side) / 2.0;
                double cell = side / size;

                var geo = new StreamGeometry();
                using (var ctx = geo.Open())
                {
                    for (int r = 0; r < size; r++)
                    {
                        for (int c = 0; c < size; c++)
                        {
                            if (!matrix[r, c]) continue;
                            double x0 = ox + c * cell;
                            double y0 = oy + r * cell;
                            double x1 = x0 + cell + 0.15;
                            double y1 = y0 + cell + 0.15;
                            ctx.BeginFigure(new Point(x0, y0), true, true);
                            ctx.LineTo(new Point(x1, y0), false, false);
                            ctx.LineTo(new Point(x1, y1), false, false);
                            ctx.LineTo(new Point(x0, y1), false, false);
                        }
                    }
                }
                geo.Freeze();
                container.Children.Add(new System.Windows.Shapes.Path { Data = geo, Fill = Brushes.Black });
            }
            catch
            {
            }
            return container;
        }

        private UIElement BuildWpfImage(LabelElement el, double w, double h)
        {
            string path = el.ImagePath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                string fallback = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logo.png");
                if (File.Exists(fallback)) path = fallback;
            }
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return new Rectangle
                {
                    Width = w,
                    Height = h,
                    Stroke = Brushes.Gray,
                    StrokeDashArray = new DoubleCollection { 3, 2 },
                    StrokeThickness = 1
                };
            }
            try
            {
                BitmapImage bi;
                if (!ImageCache.TryGetValue(path, out bi))
                {
                    bi = new BitmapImage();
                    bi.BeginInit();
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.UriSource = new Uri(path, UriKind.Absolute);
                    bi.EndInit();
                    bi.Freeze();
                    if (ImageCache.Count > 32) ImageCache.Clear();
                    ImageCache[path] = bi;
                }
                return new Image
                {
                    Source = bi,
                    Width = w,
                    Height = h,
                    Stretch = Stretch.Uniform
                };
            }
            catch
            {
                return new Rectangle { Width = w, Height = h, Stroke = Brushes.Gray, StrokeThickness = 1 };
            }
        }

        private Rectangle AddResizeHandle(Brush accent, double cx, double cy)
        {
            var handle = new Rectangle
            {
                Width = 9,
                Height = 9,
                Fill = accent,
                Stroke = Brushes.White,
                StrokeThickness = 1,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(handle, cx - 4.5);
            Canvas.SetTop(handle, cy - 4.5);
            _paperCanvas.Children.Add(handle);
            return handle;
        }

        private void UpdateSelectedVisualPosition()
        {
            if (_selected == null) return;
            double x = _selected.X * _pxPerMm;
            double y = _selected.Y * _pxPerMm;
            double w = Math.Max(4.0, _selected.Width * _pxPerMm);
            double h = Math.Max(4.0, _selected.Height * _pxPerMm);

            if (_selectedVisual != null)
            {
                Canvas.SetLeft(_selectedVisual, x);
                Canvas.SetTop(_selectedVisual, y);
            }
            if (_selBox != null)
            {
                Canvas.SetLeft(_selBox, x);
                Canvas.SetTop(_selBox, y);
            }
            double visR = Math.Min(x + w, _paperCanvas.Width - 4.5);
            double visB = Math.Min(y + h, _paperCanvas.Height - 4.5);
            double midX = x + Math.Max(4.0, (visR - x) / 2.0);
            double midY = y + Math.Max(4.0, (visB - y) / 2.0);
            double visL = Math.Max(4.5, x);

            if (_handleSE != null) { Canvas.SetLeft(_handleSE, visR - 4.5); Canvas.SetTop(_handleSE, visB - 4.5); }
            if (_handleS != null) { Canvas.SetLeft(_handleS, midX - 4.5); Canvas.SetTop(_handleS, visB - 4.5); }
            if (_handleE != null) { Canvas.SetLeft(_handleE, visR - 4.5); Canvas.SetTop(_handleE, midY - 4.5); }
            if (_handleW != null) { Canvas.SetLeft(_handleW, visL - 4.5); Canvas.SetTop(_handleW, midY - 4.5); }
        }

        private int HitTestResizeHandle(Point pt, LabelElement el)
        {
            if (el == null) return 0;
            double x = el.X * _pxPerMm;
            double y = el.Y * _pxPerMm;
            double w = Math.Max(4.0, el.Width * _pxPerMm);
            double h = Math.Max(4.0, el.Height * _pxPerMm);
            double visR = Math.Min(x + w, _paperCanvas.Width - 4.5);
            double visB = Math.Min(y + h, _paperCanvas.Height - 4.5);
            double midX = x + Math.Max(4.0, (visR - x) / 2.0);
            double midY = y + Math.Max(4.0, (visB - y) / 2.0);
            double visL = Math.Max(4.5, x);

            if (Math.Abs(pt.X - visR) <= 9.0 && Math.Abs(pt.Y - visB) <= 9.0) return 1;
            if (Math.Abs(pt.X - midX) <= 10.0 && Math.Abs(pt.Y - visB) <= 9.0) return 2;
            if (Math.Abs(pt.X - visR) <= 9.0 && Math.Abs(pt.Y - midY) <= 10.0) return 3;
            if (Math.Abs(pt.X - visL) <= 9.0 && Math.Abs(pt.Y - midY) <= 10.0) return 4;
            return 0;
        }

        private void OnWpfMouseDown(object sender, MouseButtonEventArgs e)
        {
            Focus();
            _host.Focus();
            _viewport.Focus();
            if (_template == null) return;
            Point pt = e.GetPosition(_paperCanvas);

            if (_selected != null)
            {
                int handleMode = HitTestResizeHandle(pt, _selected);
                if (handleMode > 0)
                {
                    _resizeMode = handleMode;
                    _dragging = false;
                    _dragStart = pt;
                    _origX = _selected.X;
                    _origY = _selected.Y;
                    _origW = Math.Min(_selected.Width, Math.Max(3.0, _template.WidthMm - _selected.X));
                    _origH = Math.Min(_selected.Height, Math.Max(2.0, _template.HeightMm - _selected.Y));
                    _viewport.CaptureMouse();
                    return;
                }
            }

            LabelElement hit = null;
            if (_template.Elements != null)
            {
                for (int i = _template.Elements.Count - 1; i >= 0; i--)
                {
                    var el = _template.Elements[i];
                    var rect = new Rect(el.X * _pxPerMm - 3, el.Y * _pxPerMm - 3, el.Width * _pxPerMm + 6, el.Height * _pxPerMm + 6);
                    if (rect.Contains(pt))
                    {
                        hit = el;
                        break;
                    }
                }
            }

            _selected = hit;
            RaiseSelectedChanged();

            if (_selected != null)
            {
                _dragging = true;
                _resizeMode = 0;
                _dragStart = pt;
                _origX = _selected.X;
                _origY = _selected.Y;
                _viewport.CaptureMouse();
            }
            RebuildVisuals();
        }

        private void OnWpfMouseMove(object sender, MouseEventArgs e)
        {
            if (_template == null) return;
            Point pt = e.GetPosition(_paperCanvas);

            if (_resizeMode > 0 && _selected != null)
            {
                double dxMm = (pt.X - _dragStart.X) / _pxPerMm;
                double dyMm = (pt.Y - _dragStart.Y) / _pxPerMm;
                double newX = _selected.X;
                double newW = _selected.Width;
                double newH = _selected.Height;
                if (_resizeMode == 4)
                {
                    double rightEdge = _origX + _origW;
                    newX = Math.Max(0.0, Math.Min(rightEdge - 3.0, RoundHalf(_origX + dxMm)));
                    newW = Math.Max(3.0, RoundHalf(rightEdge - newX));
                }
                else
                {
                    if (_resizeMode == 1 || _resizeMode == 3)
                    {
                        newW = Math.Max(3.0, Math.Min(_template.WidthMm - _selected.X, RoundHalf(_origW + dxMm)));
                    }
                    if (_resizeMode == 1 || _resizeMode == 2)
                    {
                        newH = Math.Max(2.0, Math.Min(_template.HeightMm - _selected.Y, RoundHalf(_origH + dyMm)));
                    }
                }
                if (newX == _selected.X && newW == _selected.Width && newH == _selected.Height) return;
                _selected.X = newX;
                _selected.Width = newW;
                _selected.Height = newH;
                _dragDirty = true;
                RebuildVisuals();
                return;
            }

            if (_dragging && _selected != null)
            {
                double dxMm = (pt.X - _dragStart.X) / _pxPerMm;
                double dyMm = (pt.Y - _dragStart.Y) / _pxPerMm;
                double nx = Math.Max(0.0, Math.Min(Math.Max(0.0, _template.WidthMm - _selected.Width), RoundHalf(_origX + dxMm)));
                double ny = Math.Max(0.0, Math.Min(Math.Max(0.0, _template.HeightMm - _selected.Height), RoundHalf(_origY + dyMm)));
                if (nx == _selected.X && ny == _selected.Y) return;
                _selected.X = nx;
                _selected.Y = ny;
                _dragDirty = true;
                UpdateSelectedVisualPosition();
                return;
            }

            if (_selected != null)
            {
                int handleMode = HitTestResizeHandle(pt, _selected);
                if (handleMode == 1) { _viewport.Cursor = Cursors.SizeNWSE; return; }
                if (handleMode == 2) { _viewport.Cursor = Cursors.SizeNS; return; }
                if (handleMode == 3 || handleMode == 4) { _viewport.Cursor = Cursors.SizeWE; return; }
            }
            _viewport.Cursor = Cursors.Arrow;
        }

        private void OnWpfMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_dragging || _resizeMode > 0)
            {
                bool wasDirty = _dragDirty;
                _dragging = false;
                _resizeMode = 0;
                _dragDirty = false;
                _viewport.ReleaseMouseCapture();
                if (wasDirty && TemplateChanged != null)
                {
                    TemplateChanged(this, EventArgs.Empty);
                }
            }
        }

        private void MoveSelected(double dx, double dy)
        {
            if (_template == null || _selected == null) return;
            double nx = _selected.X;
            double ny = _selected.Y;
            if (dx != 0.0)
            {
                nx = Math.Max(0.0, Math.Min(Math.Max(0.0, _template.WidthMm - _selected.Width), RoundHalf(_selected.X + dx)));
            }
            if (dy != 0.0)
            {
                ny = Math.Max(0.0, Math.Min(Math.Max(0.0, _template.HeightMm - _selected.Height), RoundHalf(_selected.Y + dy)));
            }
            if (nx == _selected.X && ny == _selected.Y) return;
            _selected.X = nx;
            _selected.Y = ny;
            UpdateSelectedVisualPosition();
            if (TemplateChanged != null) TemplateChanged(this, EventArgs.Empty);
        }

        private void DeleteSelected()
        {
            if (_template == null || _selected == null) return;
            _template.Elements.Remove(_selected);
            _selected = null;
            RaiseSelectedChanged();
            NotifyModified();
        }

        protected override bool ProcessCmdKey(ref System.Windows.Forms.Message msg, System.Windows.Forms.Keys keyData)
        {
            if (_template != null && _selected != null)
            {
                System.Windows.Forms.Keys keyCode = keyData & System.Windows.Forms.Keys.KeyCode;
                bool shift = (keyData & System.Windows.Forms.Keys.Shift) != 0;
                double step = shift ? 2.0 : 0.5;
                if (keyCode == System.Windows.Forms.Keys.Left) { MoveSelected(-step, 0); return true; }
                if (keyCode == System.Windows.Forms.Keys.Right) { MoveSelected(step, 0); return true; }
                if (keyCode == System.Windows.Forms.Keys.Up) { MoveSelected(0, -step); return true; }
                if (keyCode == System.Windows.Forms.Keys.Down) { MoveSelected(0, step); return true; }
                if (keyCode == System.Windows.Forms.Keys.Delete) { DeleteSelected(); return true; }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void OnWpfKeyDown(object sender, KeyEventArgs e)
        {
            if (_template == null || _selected == null) return;
            double step = (Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Shift) != 0 ? 2.0 : 0.5;
            if (e.Key == Key.Left) { MoveSelected(-step, 0); e.Handled = true; }
            else if (e.Key == Key.Right) { MoveSelected(step, 0); e.Handled = true; }
            else if (e.Key == Key.Up) { MoveSelected(0, -step); e.Handled = true; }
            else if (e.Key == Key.Down) { MoveSelected(0, step); e.Handled = true; }
            else if (e.Key == Key.Delete) { DeleteSelected(); e.Handled = true; }
        }

        private static string _cachedRustVersion;

        private static string SafeRustVersion()
        {
            if (_cachedRustVersion != null) return _cachedRustVersion;
            try { _cachedRustVersion = RustPrintCore.GetVersion(); }
            catch { _cachedRustVersion = "sidelax-core"; }
            return _cachedRustVersion;
        }

        private static double RoundHalf(double val)
        {
            return Math.Round(val * 2.0, MidpointRounding.AwayFromZero) / 2.0;
        }

        private void RaiseSelectedChanged()
        {
            if (SelectedElementChanged != null) SelectedElementChanged(this, EventArgs.Empty);
        }

        private void NotifyModified()
        {
            RebuildVisuals();
            if (TemplateChanged != null) TemplateChanged(this, EventArgs.Empty);
        }
    }
}
