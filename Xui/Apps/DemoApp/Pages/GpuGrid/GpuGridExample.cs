using Xui.Apps.DemoApp.Desktop;
using Xui.Apps.DemoApp.Examples;
using Xui.Core.Abstract.Events;
using Xui.Core.Canvas;
using Xui.Core.Canvas.Composition.GPU;
using Xui.Core.Canvas.Composition.Graphics;
using Xui.Core.DI;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using Xui.GPU.Backends;
using Xui.GPU.Hardware;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.Apps.DemoApp.Pages.GpuGrid;

public sealed class GpuGridExample : Example, IDesktopFullPage
{
    public GpuGridExample() { Title = "GPU spreadsheet"; Content = new GridScrollView(); }
    private const int CellCount = 1_000_000_000;

    private sealed class GridScrollView : ScrollView
    {
        private bool autoScroll;

        public GridScrollView()
        {
            // A canvas clip forces retained GPU leaves onto the per-sprite fallback on iOS.
            UseCompositionGroup = true;
            Direction = ScrollDirection.Both;
            Content = new Sheet();
        }

        protected override bool SupportsBounce =>
            GetService(typeof(IDeviceInfo)) is not IDeviceInfo { PrefersReducedMotion: true };

        protected override void OnActivate()
        {
            base.OnActivate();
            autoScroll = SupportsBounce;
            if (autoScroll) RequestAnimationFrame();
        }

        protected override void AnimateCore(TimeSpan previous, TimeSpan current)
        {
            base.AnimateCore(previous, current);
            if (!autoScroll) return;
            var step = (NFloat)(180 * Math.Clamp((current - previous).TotalSeconds, 0, 0.1));
            SetScrollOffset(new(ScrollOffset.X, ScrollOffset.Y + step));
            RequestAnimationFrame();
        }

        public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
        {
            if (e.Type == PointerEventType.Down) autoScroll = false;
            base.OnPointerEvent(ref e, phase);
        }

        public override void OnScrollWheel(ref ScrollWheelEventRef e)
        {
            autoScroll = false;
            base.OnScrollWheel(ref e);
        }
    }

    private sealed class Sheet : View, IScrollContent, IGpuSurface2DContent
    {
        private readonly GridRenderer renderer = new();
        private Task<GridAtlas>? preparation;
        private GridGeometry? geometry;
        private IGpuResourceDevice? device;
        private IShaderBackend? backend;
        private IImage? image;
        private bool checkedDevice;
        private bool reportFirstFrame = OperatingSystem.IsIOS() || OperatingSystem.IsMacOS() &&
            Environment.GetCommandLineArgs().Contains("--gpu-spreadsheet");
        public Size ContentSize => new((NFloat)((double)CellCount * GridGeometry.CellWidth),
            (NFloat)(((double)CellCount + 1) * GridGeometry.CellHeight));
        // The inventory has a fixed logical extent.
        public event Action? ContentSizeChanges { add { } remove { } }

        private Vector offset;
        public Vector Offset
        {
            get => offset;
            set
            {
                if (offset == value) return;
                offset = value;
                if (geometry is null || geometry.FirstColumn != FirstColumn || geometry.FirstRow != FirstRow)
                    InvalidateArrange();
                InvalidateRender();
            }
        }

        public Sheet() => Id = "GpuGrid.Sheet";

        protected override void OnActivate()
        {
            base.OnActivate();
            InvalidateArrange();
        }

        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            preparation ??= GridAtlas.Prepare();
            return base.MeasureCore(available, context);
        }

        protected override void AnimateCore(TimeSpan previous, TimeSpan current)
        {
            if (preparation is { IsCompleted: true })
            {
                InvalidateArrange();
                InvalidateRender();
            }
            else RequestAnimationFrame();
        }

        protected override void ArrangeCore(Rect rect, IMeasureContext context)
        {
            preparation ??= GridAtlas.Prepare();
            if (rect.Width <= 0 || rect.Height <= 0) return;
            if (!preparation.IsCompleted)
            {
                RequestAnimationFrame();
                return;
            }
            var atlas = preparation.GetAwaiter().GetResult();
            int col = FirstColumn, row = FirstRow;
            int cols = checked((int)Math.Ceiling(rect.Width / GridGeometry.CellWidth) + GridGeometry.BlockColumns);
            int rows = checked((int)Math.Ceiling(rect.Height / GridGeometry.CellHeight) + GridGeometry.BlockRows);
            cols = Math.Min(cols, CellCount - col);
            rows = Math.Min(rows, CellCount - row);
            if (geometry is null || geometry.FirstRow != row || geometry.FirstColumn != col || geometry.Rows != rows || geometry.Columns != cols)
                geometry = new GridGeometry(atlas, row, col, rows, cols);
        }

        protected override void RenderCore(IContext ctx)
        {
            if (Frame.Width <= 0 || Frame.Height <= 0) return;
            if (geometry is null)
            {
                ctx.SetFill(Colors.White);
                ctx.FillRect(Frame);
                return;
            }
            if (!checkedDevice)
            {
                // Windows and Android already own a hardware 2D target. Keep the batch in that pass.
                if (!OperatingSystem.IsWindows() && !OperatingSystem.IsAndroid())
                    device = GetService(typeof(IGpuDevice)) as IGpuResourceDevice;
                if (device is not null) backend = GetService(typeof(IShaderBackend)) as IShaderBackend;
                checkedDevice = true;
            }
            var failure = GpuSurfaceFailure.None;
            if (device is not null && backend is not null &&
                ctx.GpuSurface(new GroupOptions { Key = this, Bounds = Frame, HasUpdates = true }, out failure))
            {
                if (reportFirstFrame) ReportFrame($"GPU ({device.BackendName})");
                return;
            }

            if (reportFirstFrame)
                ReportFrame(device is null ? "canvas (no GPU device)" :
                    backend is null ? "canvas (no shader backend)" : $"canvas ({failure})");

            if (image is null && GetService(typeof(IImage)) is IImage nextImage)
            {
                nextImage.LoadPixels(GridAtlas.Width, GridAtlas.Height, preparation!.GetAwaiter().GetResult().Pixels);
                image = nextImage;
            }
            if (image is null) return;
            ctx.Save();
            try
            {
                ctx.BeginPath(); ctx.Rect(Frame); ctx.Clip();
                ctx.SetFill(Colors.White); ctx.FillRect(Frame);
                ctx.Translate((Frame.X - (NFloat)OffsetX, Frame.Y - (NFloat)OffsetY));
                ctx.DrawAtlas(image, geometry.Sprites);
                ctx.Translate((0, (NFloat)OffsetY));
                ctx.DrawAtlas(image, geometry.Headers);
            }
            finally { ctx.Restore(); }
        }

        private void ReportFrame(string backendName)
        {
            reportFirstFrame = false;
            Console.Error.WriteLine($"GPU spreadsheet frame: {backendName}");
        }

        private int FirstColumn => BlockStart(offset.X, GridGeometry.CellWidth, GridGeometry.BlockColumns);
        private int FirstRow => BlockStart(offset.Y, GridGeometry.CellHeight, GridGeometry.BlockRows);

        private static int BlockStart(NFloat position, int cellSize, int blockSize)
        {
            int cell = Math.Clamp((int)(position / cellSize), 0, CellCount - 1);
            return cell - cell % blockSize;
        }

        private double OffsetX => offset.X - (double)geometry!.FirstColumn * GridGeometry.CellWidth;
        private double OffsetY => offset.Y - (double)geometry!.FirstRow * GridGeometry.CellHeight;

        void IGpuSurfaceContent.Render(IGpuRenderTarget target) => renderer.Render(device!, backend!, target,
            preparation!.GetAwaiter().GetResult(), geometry!, (float)Frame.Width, (float)Frame.Height, (float)OffsetX, (float)OffsetY);

        protected override void OnDeactivate()
        {
            renderer.Dispose(); geometry = null; device = null; backend = null; checkedDevice = false;
            (image as IDisposable)?.Dispose(); image = null;
            base.OnDeactivate();
        }
    }
}
