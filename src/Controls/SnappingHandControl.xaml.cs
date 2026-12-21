namespace Beshkan.Controls;

using System;
using System.IO;
using System.Resources;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Beshkan.Models;
using BitmapDecoder = System.Windows.Media.Imaging.BitmapDecoder;
using BitmapCreateOptions = System.Windows.Media.Imaging.BitmapCreateOptions;
using BitmapCacheOption = System.Windows.Media.Imaging.BitmapCacheOption;
using BitmapSource = System.Windows.Media.Imaging.BitmapSource;
using Color = System.Windows.Media.Color;
using CubicEase = System.Windows.Media.Animation.CubicEase;
using DiscreteInt32KeyFrame = System.Windows.Media.Animation.DiscreteInt32KeyFrame;
using DoubleAnimation = System.Windows.Media.Animation.DoubleAnimation;
using DoubleAnimationUsingKeyFrames = System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames;
using EasingMode = System.Windows.Media.Animation.EasingMode;
using FormatConvertedBitmap = System.Windows.Media.Imaging.FormatConvertedBitmap;
using ImageSource = System.Windows.Media.ImageSource;
using Int32AnimationUsingKeyFrames = System.Windows.Media.Animation.Int32AnimationUsingKeyFrames;
using KeySpline = System.Windows.Media.Animation.KeySpline;
using KeyTime = System.Windows.Media.Animation.KeyTime;
using LinearDoubleKeyFrame = System.Windows.Media.Animation.LinearDoubleKeyFrame;
using PixelFormats = System.Windows.Media.PixelFormats;
using Point = System.Windows.Point;
using RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior;
using RotateTransform = System.Windows.Media.RotateTransform;
using ScaleTransform = System.Windows.Media.ScaleTransform;
using SineEase = System.Windows.Media.Animation.SineEase;
using SplineDoubleKeyFrame = System.Windows.Media.Animation.SplineDoubleKeyFrame;
using Storyboard = System.Windows.Media.Animation.Storyboard;
using TranslateTransform = System.Windows.Media.TranslateTransform;

public enum HandSnapState
{
    Idle,
    Connecting,
    Connected,
    Failed
}

public readonly record struct HandSkinShades(
    Color Base,
    Color Highlight,
    Color Specular,
    Color MidShadow,
    Color DeepCrease,
    Color Outline
);

public partial class SnappingHandControl : UserControl
{
    public const int TotalFrameCount = 6;
    private const int ConnectedFrameIndex = 5;

    private static readonly Lazy<BitmapSource[]> BaseFramesLazy = new(LoadAllBaseFrames);

    public static readonly DependencyProperty HandStateProperty = DependencyProperty.Register(
        nameof(HandState),
        typeof(HandSnapState),
        typeof(SnappingHandControl),
        new PropertyMetadata(HandSnapState.Idle, OnHandStateChanged)
    );

    public static readonly DependencyProperty SkinColorProperty = DependencyProperty.Register(
        nameof(SkinColor),
        typeof(Color),
        typeof(SnappingHandControl),
        new PropertyMetadata(Color.FromRgb(0xFF, 0xFF, 0xFF), OnSkinColorChanged)
    );

    public static readonly DependencyProperty FrameIndexProperty = DependencyProperty.Register(
        nameof(FrameIndex),
        typeof(int),
        typeof(SnappingHandControl),
        new PropertyMetadata(0, OnFrameIndexChanged)
    );

    public static readonly RoutedEvent ClickEvent = EventManager.RegisterRoutedEvent(
        nameof(Click),
        RoutingStrategy.Bubble,
        typeof(RoutedEventHandler),
        typeof(SnappingHandControl)
    );

    public HandSnapState HandState
    {
        get => (HandSnapState)GetValue(HandStateProperty);
        set => SetValue(HandStateProperty, value);
    }

    public Color SkinColor
    {
        get => (Color)GetValue(SkinColorProperty);
        set => SetValue(SkinColorProperty, value);
    }

    public int FrameIndex
    {
        get => (int)GetValue(FrameIndexProperty);
        set => SetValue(FrameIndexProperty, value);
    }

    public ImageSource? CurrentFrameSource => HandFrameImage?.Source;

    public event RoutedEventHandler Click
    {
        add => AddHandler(ClickEvent, value);
        remove => RemoveHandler(ClickEvent, value);
    }

    private readonly BitmapSource[] _displayFrames = new BitmapSource[TotalFrameCount];
    private Storyboard? _activeStoryboard;
    private Storyboard? _activeHaloStoryboard;

    public SnappingHandControl()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        ApplySkinTint(SkinColor);
        ApplyActiveFrame();
    }

    public static HandSkinShades DeriveSkinShades(Color skinColor)
    {
        Color baseCol = Color.FromRgb(skinColor.R, skinColor.G, skinColor.B);
        Color highCol = ThemePalette.ShiftBrightness(baseCol, 0.08);
        Color specCol = ThemePalette.ShiftBrightness(baseCol, 0.18);
        Color midCol = ThemePalette.ShiftBrightness(baseCol, -0.10);
        Color creaseCol = ThemePalette.ShiftBrightness(baseCol, -0.20);
        Color outlineCol = ThemePalette.ShiftBrightness(baseCol, -0.30);

        return new HandSkinShades(baseCol, highCol, specCol, midCol, creaseCol, outlineCol);
    }

    public BitmapSource GetDisplayFrame(int index)
    {
        int clamped = Math.Clamp(index, 0, TotalFrameCount - 1);
        return _displayFrames[clamped];
    }

    private static BitmapSource[] LoadAllBaseFrames()
    {
        var assembly = typeof(SnappingHandControl).Assembly;
        var resourceManager = new ResourceManager("Beshkan.g", assembly);
        var frames = new BitmapSource[TotalFrameCount];

        for (int i = 0; i < TotalFrameCount; i++)
        {
            using Stream? stream = OpenFrameStream(resourceManager, i);
            if (stream == null)
            {
                throw new InvalidOperationException($"Missing embedded snap frame resource for index {i}.");
            }

            var decoder = BitmapDecoder.Create(
                stream,
                BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnLoad
            );
            BitmapSource decoded = decoder.Frames[0];
            BitmapSource bgra = decoded.Format == PixelFormats.Bgra32
                ? decoded
                : new FormatConvertedBitmap(decoded, PixelFormats.Bgra32, null, 0);

            if (bgra.CanFreeze && !bgra.IsFrozen)
            {
                bgra.Freeze();
            }

            frames[i] = bgra;
        }

        return frames;
    }

    private static Stream? OpenFrameStream(ResourceManager resourceManager, int index)
    {
        if (UriParser.IsKnownScheme("pack") && Application.Current != null)
        {
            var packUri = new Uri(
                $"pack://application:,,,/Beshkan;component/Assets/SnapFrames/frame_{index}.png",
                UriKind.Absolute
            );
            var info = Application.GetResourceStream(packUri);
            if (info?.Stream != null)
            {
                return info.Stream;
            }
        }

        return resourceManager.GetStream($"assets/snapframes/frame_{index}.png");
    }

    private static BitmapSource BuildTintedFrame(BitmapSource source, Color skin, int frameIndex)
    {
        if (skin.R >= 254 && skin.G >= 254 && skin.B >= 254)
        {
            return source;
        }

        int width = source.PixelWidth;
        int height = source.PixelHeight;
        int stride = width * 4;
        byte[] pixels = new byte[height * stride];
        source.CopyPixels(pixels, stride, 0);

        for (int y = 0; y < height; y++)
        {
            bool inStarY = frameIndex is >= 1 and <= 4 && y < 140;
            int rowOffset = y * stride;

            for (int x = 0; x < width; x++)
            {
                int idx = rowOffset + x * 4;
                byte alpha = pixels[idx + 3];
                if (alpha == 0)
                {
                    continue;
                }

                double r = pixels[idx + 2];
                double g = pixels[idx + 1];
                double b = pixels[idx];
                double lum = 0.299 * r + 0.587 * g + 0.114 * b;
                double whiteness = Math.Clamp((lum - 27.0) / 228.0, 0.0, 1.0);

                bool isStar = inStarY && x < 188;
                byte targetR = isStar ? (byte)255 : skin.R;
                byte targetG = isStar ? (byte)251 : skin.G;
                byte targetB = isStar ? (byte)230 : skin.B;

                pixels[idx + 2] = (byte)Math.Clamp(Math.Round(35.0 + whiteness * (targetR - 35.0)), 0.0, 255.0);
                pixels[idx + 1] = (byte)Math.Clamp(Math.Round(24.0 + whiteness * (targetG - 24.0)), 0.0, 255.0);
                pixels[idx] = (byte)Math.Clamp(Math.Round(21.0 + whiteness * (targetB - 21.0)), 0.0, 255.0);
            }
        }

        var tinted = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
        tinted.Freeze();
        return tinted;
    }

    private void ApplySkinTint(Color color)
    {
        BitmapSource[] baseFrames = BaseFramesLazy.Value;
        for (int i = 0; i < TotalFrameCount; i++)
        {
            _displayFrames[i] = BuildTintedFrame(baseFrames[i], color, i);
        }

        ApplyActiveFrame();
    }

    private void ApplyActiveFrame()
    {
        if (HandFrameImage == null)
        {
            return;
        }

        int clamped = Math.Clamp(FrameIndex, 0, TotalFrameCount - 1);
        BitmapSource? frame = _displayFrames[clamped];
        if (frame != null)
        {
            HandFrameImage.Source = frame;
        }
    }

    private static void OnHandStateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SnappingHandControl control)
        {
            control.TransitionToState((HandSnapState)e.NewValue);
        }
    }

    private static void OnSkinColorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SnappingHandControl control)
        {
            control.ApplySkinTint((Color)e.NewValue);
        }
    }

    private static void OnFrameIndexChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SnappingHandControl control)
        {
            control.ApplyActiveFrame();
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ApplySkinTint(SkinColor);
        TransitionToState(HandState);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        StopActiveStoryboards();
    }

    private void StopActiveStoryboards()
    {
        if (_activeStoryboard != null)
        {
            _activeStoryboard.Stop(this);
            _activeStoryboard = null;
        }

        if (_activeHaloStoryboard != null)
        {
            _activeHaloStoryboard.Stop(this);
            _activeHaloStoryboard = null;
        }
    }

    private void ResetVisualElements()
    {
        if (YellowHalo != null)
        {
            YellowHalo.Opacity = 0;
        }
        if (ErrorRing != null)
        {
            ErrorRing.Opacity = 0;
        }
        if (ShockwaveEllipse != null)
        {
            ShockwaveEllipse.Opacity = 0;
        }
        if (SnapRaysCanvas != null)
        {
            SnapRaysCanvas.Opacity = 0;
        }
        if (Sparkle1 != null)
        {
            Sparkle1.Opacity = 0;
        }
        if (Sparkle2 != null)
        {
            Sparkle2.Opacity = 0;
        }
        if (Sparkle3 != null)
        {
            Sparkle3.Opacity = 0;
        }

        if (HandTranslateTransform != null)
        {
            HandTranslateTransform.X = 0;
            HandTranslateTransform.Y = 0;
        }
        if (HandRotateTransform != null)
        {
            HandRotateTransform.Angle = 0;
        }

        FrameIndex = 0;
    }

    private void TransitionToState(HandSnapState state)
    {
        StopActiveStoryboards();
        ResetVisualElements();

        switch (state)
        {
            case HandSnapState.Idle:
                FrameIndex = 0;
                if (HandTranslateTransform != null)
                {
                    var floatAnim = new DoubleAnimation(-3.0, 3.0, TimeSpan.FromSeconds(1.8))
                    {
                        AutoReverse = true,
                        RepeatBehavior = RepeatBehavior.Forever,
                        EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                    };
                    Storyboard.SetTarget(floatAnim, HandTranslateTransform);
                    Storyboard.SetTargetProperty(floatAnim, new PropertyPath(TranslateTransform.YProperty));

                    _activeStoryboard = new Storyboard();
                    _activeStoryboard.Children.Add(floatAnim);
                    _activeStoryboard.Begin(this, true);
                }
                break;

            case HandSnapState.Connecting:
                _activeStoryboard = new Storyboard { RepeatBehavior = RepeatBehavior.Forever };

                var frameAnim = new Int32AnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(1.4) };
                frameAnim.KeyFrames.Add(new DiscreteInt32KeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                frameAnim.KeyFrames.Add(new DiscreteInt32KeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.36))));
                frameAnim.KeyFrames.Add(new DiscreteInt32KeyFrame(2, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.56))));
                frameAnim.KeyFrames.Add(new DiscreteInt32KeyFrame(3, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.74))));
                frameAnim.KeyFrames.Add(new DiscreteInt32KeyFrame(4, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.92))));
                frameAnim.KeyFrames.Add(new DiscreteInt32KeyFrame(5, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.10))));
                Storyboard.SetTarget(frameAnim, this);
                Storyboard.SetTargetProperty(frameAnim, new PropertyPath(FrameIndexProperty));
                _activeStoryboard.Children.Add(frameAnim);

                if (HandRotateTransform != null)
                {
                    var tiltAnim = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(1.4) };
                    tiltAnim.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                    tiltAnim.KeyFrames.Add(new SplineDoubleKeyFrame(-4.5, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.30)), new KeySpline(0.4, 0.0, 0.2, 1.0)));
                    tiltAnim.KeyFrames.Add(new SplineDoubleKeyFrame(3.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.42)), new KeySpline(0.2, 0.8, 0.2, 1.0)));
                    tiltAnim.KeyFrames.Add(new SplineDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.10)), new KeySpline(0.4, 0.0, 0.2, 1.0)));
                    tiltAnim.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.4))));
                    Storyboard.SetTarget(tiltAnim, HandRotateTransform);
                    Storyboard.SetTargetProperty(tiltAnim, new PropertyPath(RotateTransform.AngleProperty));
                    _activeStoryboard.Children.Add(tiltAnim);
                }

                if (HandTranslateTransform != null)
                {
                    var liftAnim = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(1.4) };
                    liftAnim.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                    liftAnim.KeyFrames.Add(new SplineDoubleKeyFrame(3.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.30)), new KeySpline(0.4, 0.0, 0.2, 1.0)));
                    liftAnim.KeyFrames.Add(new SplineDoubleKeyFrame(-4.5, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.42)), new KeySpline(0.2, 0.8, 0.2, 1.0)));
                    liftAnim.KeyFrames.Add(new SplineDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.10)), new KeySpline(0.4, 0.0, 0.2, 1.0)));
                    liftAnim.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.4))));
                    Storyboard.SetTarget(liftAnim, HandTranslateTransform);
                    Storyboard.SetTargetProperty(liftAnim, new PropertyPath(TranslateTransform.YProperty));
                    _activeStoryboard.Children.Add(liftAnim);
                }

                _activeStoryboard.Begin(this, true);
                break;

            case HandSnapState.Connected:
                FrameIndex = ConnectedFrameIndex;
                _activeStoryboard = new Storyboard();

                if (HandRotateTransform != null)
                {
                    var recoilTilt = new DoubleAnimation(-3.5, 0.0, TimeSpan.FromSeconds(0.22))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    };
                    Storyboard.SetTarget(recoilTilt, HandRotateTransform);
                    Storyboard.SetTargetProperty(recoilTilt, new PropertyPath(RotateTransform.AngleProperty));
                    _activeStoryboard.Children.Add(recoilTilt);
                }

                if (HandTranslateTransform != null)
                {
                    var recoilLift = new DoubleAnimation(-5.0, 0.0, TimeSpan.FromSeconds(0.22))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    };
                    Storyboard.SetTarget(recoilLift, HandTranslateTransform);
                    Storyboard.SetTargetProperty(recoilLift, new PropertyPath(TranslateTransform.YProperty));
                    _activeStoryboard.Children.Add(recoilLift);
                }

                if (ShockwaveEllipse != null && ShockwaveScale != null)
                {
                    var shockOpacity = new DoubleAnimation(1.0, 0.0, TimeSpan.FromSeconds(0.65));
                    Storyboard.SetTarget(shockOpacity, ShockwaveEllipse);
                    Storyboard.SetTargetProperty(shockOpacity, new PropertyPath(UIElement.OpacityProperty));
                    _activeStoryboard.Children.Add(shockOpacity);

                    var shockX = new DoubleAnimation(0.2, 1.8, TimeSpan.FromSeconds(0.65))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    };
                    Storyboard.SetTarget(shockX, ShockwaveScale);
                    Storyboard.SetTargetProperty(shockX, new PropertyPath(ScaleTransform.ScaleXProperty));
                    _activeStoryboard.Children.Add(shockX);

                    var shockY = new DoubleAnimation(0.2, 1.8, TimeSpan.FromSeconds(0.65))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    };
                    Storyboard.SetTarget(shockY, ShockwaveScale);
                    Storyboard.SetTargetProperty(shockY, new PropertyPath(ScaleTransform.ScaleYProperty));
                    _activeStoryboard.Children.Add(shockY);
                }

                if (SnapRaysCanvas != null && RaysScale != null)
                {
                    var raysOpacity = new DoubleAnimation(1.0, 0.0, TimeSpan.FromSeconds(0.55));
                    Storyboard.SetTarget(raysOpacity, SnapRaysCanvas);
                    Storyboard.SetTargetProperty(raysOpacity, new PropertyPath(UIElement.OpacityProperty));
                    _activeStoryboard.Children.Add(raysOpacity);

                    var raysX = new DoubleAnimation(0.3, 1.4, TimeSpan.FromSeconds(0.55));
                    Storyboard.SetTarget(raysX, RaysScale);
                    Storyboard.SetTargetProperty(raysX, new PropertyPath(ScaleTransform.ScaleXProperty));
                    _activeStoryboard.Children.Add(raysX);

                    var raysY = new DoubleAnimation(0.3, 1.4, TimeSpan.FromSeconds(0.55));
                    Storyboard.SetTarget(raysY, RaysScale);
                    Storyboard.SetTargetProperty(raysY, new PropertyPath(ScaleTransform.ScaleYProperty));
                    _activeStoryboard.Children.Add(raysY);
                }

                AddSparkleAnimation(_activeStoryboard, Sparkle1, Sparkle1Scale, Sparkle1Rotate, 0.7);
                AddSparkleAnimation(_activeStoryboard, Sparkle2, Sparkle2Scale, Sparkle2Rotate, 0.6);
                AddSparkleAnimation(_activeStoryboard, Sparkle3, Sparkle3Scale, Sparkle3Rotate, 0.5);

                _activeStoryboard.Begin(this, true);

                if (YellowHalo != null && HaloScale != null)
                {
                    YellowHalo.Opacity = 0.8;
                    var haloBreathe = new DoubleAnimation(0.65, 1.0, TimeSpan.FromSeconds(1.2))
                    {
                        AutoReverse = true,
                        RepeatBehavior = RepeatBehavior.Forever,
                        EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                    };
                    Storyboard.SetTarget(haloBreathe, YellowHalo);
                    Storyboard.SetTargetProperty(haloBreathe, new PropertyPath(UIElement.OpacityProperty));

                    var haloScaleX = new DoubleAnimation(0.95, 1.06, TimeSpan.FromSeconds(1.2))
                    {
                        AutoReverse = true,
                        RepeatBehavior = RepeatBehavior.Forever,
                        EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                    };
                    Storyboard.SetTarget(haloScaleX, HaloScale);
                    Storyboard.SetTargetProperty(haloScaleX, new PropertyPath(ScaleTransform.ScaleXProperty));

                    var haloScaleY = new DoubleAnimation(0.95, 1.06, TimeSpan.FromSeconds(1.2))
                    {
                        AutoReverse = true,
                        RepeatBehavior = RepeatBehavior.Forever,
                        EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                    };
                    Storyboard.SetTarget(haloScaleY, HaloScale);
                    Storyboard.SetTargetProperty(haloScaleY, new PropertyPath(ScaleTransform.ScaleYProperty));

                    _activeHaloStoryboard = new Storyboard();
                    _activeHaloStoryboard.Children.Add(haloBreathe);
                    _activeHaloStoryboard.Children.Add(haloScaleX);
                    _activeHaloStoryboard.Children.Add(haloScaleY);
                    _activeHaloStoryboard.Begin(this, true);
                }
                break;

            case HandSnapState.Failed:
                FrameIndex = 0;
                if (HandTranslateTransform != null)
                {
                    var shake = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(0.55) };
                    shake.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                    shake.KeyFrames.Add(new LinearDoubleKeyFrame(-8.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.08))));
                    shake.KeyFrames.Add(new LinearDoubleKeyFrame(8.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.16))));
                    shake.KeyFrames.Add(new LinearDoubleKeyFrame(-6.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.24))));
                    shake.KeyFrames.Add(new LinearDoubleKeyFrame(6.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.32))));
                    shake.KeyFrames.Add(new LinearDoubleKeyFrame(-3.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.40))));
                    shake.KeyFrames.Add(new LinearDoubleKeyFrame(3.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.48))));
                    shake.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.55))));
                    Storyboard.SetTarget(shake, HandTranslateTransform);
                    Storyboard.SetTargetProperty(shake, new PropertyPath(TranslateTransform.XProperty));

                    _activeStoryboard = new Storyboard();
                    _activeStoryboard.Children.Add(shake);

                    if (ErrorRing != null && ErrorRingScale != null)
                    {
                        var errOp = new DoubleAnimation(0.9, 0.0, TimeSpan.FromSeconds(0.55));
                        Storyboard.SetTarget(errOp, ErrorRing);
                        Storyboard.SetTargetProperty(errOp, new PropertyPath(UIElement.OpacityProperty));
                        _activeStoryboard.Children.Add(errOp);

                        var errScaleX = new DoubleAnimation(0.6, 1.3, TimeSpan.FromSeconds(0.55));
                        Storyboard.SetTarget(errScaleX, ErrorRingScale);
                        Storyboard.SetTargetProperty(errScaleX, new PropertyPath(ScaleTransform.ScaleXProperty));
                        _activeStoryboard.Children.Add(errScaleX);

                        var errScaleY = new DoubleAnimation(0.6, 1.3, TimeSpan.FromSeconds(0.55));
                        Storyboard.SetTarget(errScaleY, ErrorRingScale);
                        Storyboard.SetTargetProperty(errScaleY, new PropertyPath(ScaleTransform.ScaleYProperty));
                        _activeStoryboard.Children.Add(errScaleY);
                    }

                    _activeStoryboard.Begin(this, true);
                }
                break;
        }
    }

    private static void AddSparkleAnimation(
        Storyboard sb,
        Canvas? sparkle,
        ScaleTransform? scale,
        RotateTransform? rotate,
        double durationSeconds)
    {
        if (sparkle == null || scale == null || rotate == null)
        {
            return;
        }

        var duration = TimeSpan.FromSeconds(durationSeconds);

        var opAnim = new DoubleAnimation(1.0, 0.0, duration);
        Storyboard.SetTarget(opAnim, sparkle);
        Storyboard.SetTargetProperty(opAnim, new PropertyPath(UIElement.OpacityProperty));
        sb.Children.Add(opAnim);

        var scX = new DoubleAnimation(0.2, 1.3, duration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Storyboard.SetTarget(scX, scale);
        Storyboard.SetTargetProperty(scX, new PropertyPath(ScaleTransform.ScaleXProperty));
        sb.Children.Add(scX);

        var scY = new DoubleAnimation(0.2, 1.3, duration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Storyboard.SetTarget(scY, scale);
        Storyboard.SetTargetProperty(scY, new PropertyPath(ScaleTransform.ScaleYProperty));
        sb.Children.Add(scY);

        var rot = new DoubleAnimation(0.0, 90.0, duration);
        Storyboard.SetTarget(rot, rotate);
        Storyboard.SetTargetProperty(rot, new PropertyPath(RotateTransform.AngleProperty));
        sb.Children.Add(rot);
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        if (HandScaleTransform != null)
        {
            var scaleAnim = new DoubleAnimation(1.0, 1.04, TimeSpan.FromSeconds(0.18))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            HandScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            HandScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (HandScaleTransform != null)
        {
            var scaleAnim = new DoubleAnimation(1.04, 1.0, TimeSpan.FromSeconds(0.18))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            HandScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            HandScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        CaptureMouse();
        e.Handled = true;
        Focus();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
            Point pos = e.GetPosition(this);
            if (pos.X >= 0 && pos.X <= ActualWidth && pos.Y >= 0 && pos.Y <= ActualHeight)
            {
                RaiseClickEvent();
            }
            e.Handled = true;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Enter || e.Key == Key.Space)
        {
            RaiseClickEvent();
            e.Handled = true;
        }
    }

    private void RaiseClickEvent()
    {
        RaiseEvent(new RoutedEventArgs(ClickEvent, this));
    }
}
