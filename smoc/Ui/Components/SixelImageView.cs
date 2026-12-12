using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using Terminal.Gui.App;
using Terminal.Gui.Drawing;
using Terminal.Gui.Drivers;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using Color = Terminal.Gui.Drawing.Color;

namespace Smoc.Ui.Components;

/// <summary>
/// A view that renders images using Sixel graphics sequences.
/// </summary>
public sealed class SixelImageView : ImageView {
  private readonly object _imageLock = new();
  private Image<Rgba32>? _image;
  private CancellationTokenSource? _cancellationTokenSource;
  private IDriver? _subscribedDriver;
  private IDriver? _driverOverride;

  /// <summary>
  /// Gets or sets the driver used for Sixel detection. Defaults to <see cref="View.App"/>'s driver.
  /// </summary>
  /// <remarks>
  /// Overriding this property is primarily intended for unit testing, allowing mock drivers to be injected
  /// without requiring a fully initialized <see cref="IApplication"/> runtime environment.
  /// </remarks>
  public IDriver? Driver {
    get => _driverOverride ?? App?.Driver;
    set {
      _driverOverride = value;
      EnsureDriverSubscribed();
    }
  }

  /// <summary>
  /// Initializes a new instance of the <see cref="SixelImageView"/> class.
  /// </summary>
  /// <param name="image">The initial image to display.</param>
  public SixelImageView(Image<Rgba32>? image = null) {
    _image = image;
    Initialized += OnInitialized;
  }

  /// <summary>
  /// Clears the currently displayed image.
  /// </summary>
  public void ClearImage() {
    _cancellationTokenSource?.Cancel();
    _cancellationTokenSource?.Dispose();
    _cancellationTokenSource = null;

    bool hadImage;
    lock (_imageLock) {
      hadImage = _image is not null;
      _image?.Dispose();
      _image = null;
    }

    if (!hadImage && Image is null) {
      return;
    }

    Image = null;
    SetNeedsDraw();
  }

  /// <summary>
  /// Sets a new image to display.
  /// </summary>
  /// <param name="image">The image to display.</param>
  public void SetImage(Image<Rgba32> image) {
    lock (_imageLock) {
      var oldImage = _image;
      _image = image;
      if (oldImage is not null && !ReferenceEquals(oldImage, image)) {
        oldImage.Dispose();
      }
    }

    UpdateSixelData();
  }

  /// <inheritdoc />
  protected override void OnFrameChanged(in System.Drawing.Rectangle frame) {
    base.OnFrameChanged(frame);
    UpdateSixelData();
  }

  private void OnInitialized(object? sender, EventArgs e) {
    EnsureDriverSubscribed();
    UpdateSixelData();
  }

  private void EnsureDriverSubscribed() {
    var driver = Driver;
    if (ReferenceEquals(_subscribedDriver, driver)) {
      return;
    }

    if (_subscribedDriver is not null) {
      _subscribedDriver.SixelSupportChanged -= OnSixelSupportChanged;
    }

    _subscribedDriver = driver;
    if (_subscribedDriver is not null) {
      _subscribedDriver.SixelSupportChanged += OnSixelSupportChanged;
    }
  }

  private void OnSixelSupportChanged(object? sender, ValueChangedEventArgs<SixelSupportResult?> e) {
    bool hasImage;
    lock (_imageLock) {
      hasImage = _image is not null;
    }

    if (e.NewValue is { IsSupported: true } && hasImage) {
      SetNeedsLayout();
      UpdateSixelData();
    }
  }

  private void UpdateSixelData() {
    lock (_imageLock) {
      if (_image is null) {
        return;
      }
    }

    if (Driver?.SixelSupport is not { IsSupported: true }) {
      return;
    }

    if (Viewport.Width <= 0 || Viewport.Height <= 0) {
      return;
    }

    _cancellationTokenSource?.Cancel();
    _cancellationTokenSource?.Dispose();
    _cancellationTokenSource = new CancellationTokenSource();
    CancellationToken token = _cancellationTokenSource.Token;

    Task.Run(() => {
      Color[,] data;
      try {
        data = GenerateSixelData(token);
      } catch (OperationCanceledException) {
        return;
      } catch (Exception ex) {
        Logging.Warning($"Failed to render album art: {ex.Message}");
        return;
      }

      if (token.IsCancellationRequested || App is null) {
        return;
      }

      App.Invoke(() => {
        if (token.IsCancellationRequested) {
          return;
        }

        Image = data;
        SetNeedsDraw();
      });
    }, token);
  }

  private Color[,] GenerateSixelData(CancellationToken token) {
    var support = Driver?.SixelSupport;
    if (support is not { IsSupported: true }) {
      throw new InvalidOperationException("Sixel not supported.");
    }

    if (Viewport.Width <= 0 || Viewport.Height <= 0) {
      throw new InvalidOperationException("Viewport must have positive dimensions to generate Sixel data.");
    }

    int pixelsPerCellX = support.Resolution.Width;
    int pixelsPerCellY = support.Resolution.Height;
    int targetWidthInPixels = Viewport.Width * pixelsPerCellX;
    int targetHeightInPixels = Viewport.Height * pixelsPerCellY;

    if (targetWidthInPixels <= 0 || targetHeightInPixels <= 0) {
      throw new InvalidOperationException("Target pixel dimensions must be positive to generate Sixel data.");
    }

    Image<Rgba32> resizedImage;
    lock (_imageLock) {
      token.ThrowIfCancellationRequested();
      if (_image is null) {
        throw new InvalidOperationException("Image is null.");
      }

      double widthScale = (double)targetWidthInPixels / _image.Width;
      double heightScale = (double)targetHeightInPixels / _image.Height;
      double scale = Math.Min(widthScale, heightScale);

      int newWidth = Math.Max(1, (int)(_image.Width * scale));
      int newHeight = Math.Max(1, (int)(_image.Height * scale));

      resizedImage = _image.Clone(i => i.Resize(newWidth, newHeight));
    }

    using (resizedImage) {
      return ConvertToColorArray(resizedImage);
    }
  }

  private static Color[,] ConvertToColorArray(Image<Rgba32> image) {
    int width = image.Width;
    int height = image.Height;
    var colors = new Color[width, height];

    for (var x = 0; x < width; x++) {
      for (var y = 0; y < height; y++) {
        var pixel = image[x, y];
        colors[x, y] = new(pixel.R, pixel.G, pixel.B);
      }
    }

    return colors;
  }

  /// <inheritdoc />
  protected override void Dispose(bool disposing) {
    if (disposing) {
      if (_subscribedDriver is not null) {
        _subscribedDriver.SixelSupportChanged -= OnSixelSupportChanged;
        _subscribedDriver = null;
      }

      _cancellationTokenSource?.Cancel();
      _cancellationTokenSource?.Dispose();
      _cancellationTokenSource = null;

      lock (_imageLock) {
        _image?.Dispose();
        _image = null;
      }
    }

    base.Dispose(disposing);
  }
}
