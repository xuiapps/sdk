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
            Direction = ScrollDirection.Both;
            VirtualContentSize = new((NFloat)((double)CellCount * GridGeometry.CellWidth),
                (NFloat)(((double)CellCount + 1) * GridGeometry.CellHeight));
            var sheet = new Sheet();
            Content = sheet;
            ScrollChanged += sheet.SetOffset;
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

    private sealed class Sheet : View, IGpuSurface2DContent
    {
        private readonly GridRenderer renderer = new();
        private Task<GridAtlas>? preparation;
        private GridGeometry? geometry;
        private IGpuResourceDevice? device;
        private IShaderBackend? backend;
        private IImage? image;
        private bool checkedDevice;
        private bool reportFirstFrame = OperatingSystem.IsMacOS() &&
            Environment.GetCommandLineArgs().Contains("--gpu-spreadsheet");
        private double x, y;
        public void SetOffset(Vector offset)
        {
            x = offset.X;
            y = offset.Y;
            InvalidateRender();
        }

        public Sheet() => Id = "GpuGrid.Sheet";
        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            preparation ??= GridAtlas.Prepare();
            return base.MeasureCore(available, context);
        }

        protected override void AnimateCore(TimeSpan previous, TimeSpan current)
        {
            if (preparation is { IsCompleted: true }) InvalidateRender();
            else RequestAnimationFrame();
        }

        protected override void RenderCore(IContext ctx)
        {
            preparation ??= GridAtlas.Prepare();
            if (Frame.Width <= 0 || Frame.Height <= 0) return;
            if (!preparation.IsCompleted)
            {
                ctx.SetFill(Colors.White); ctx.FillRect(Frame);
                RequestAnimationFrame(); return;
            }
            var atlas = preparation.GetAwaiter().GetResult();
            int col = Math.Clamp((int)(x / GridGeometry.CellWidth), 0, CellCount - 1);
            int row = Math.Clamp((int)(y / GridGeometry.CellHeight), 0, CellCount - 1);
            col -= col % GridGeometry.BlockColumns;
            row -= row % GridGeometry.BlockRows;
            int cols = checked((int)Math.Ceiling(Frame.Width / GridGeometry.CellWidth) + GridGeometry.BlockColumns);
            int rows = checked((int)Math.Ceiling(Frame.Height / GridGeometry.CellHeight) + GridGeometry.BlockRows);
            cols = Math.Min(cols, CellCount - col);
            rows = Math.Min(rows, CellCount - row);
            if (geometry is null || geometry.FirstRow != row || geometry.FirstColumn != col || geometry.Rows != rows || geometry.Columns != cols)
                geometry = new GridGeometry(atlas, row, col, rows, cols);

            if (!checkedDevice)
            {
                // Windows and Android already own a hardware 2D target. Keep the batch in that pass.
                if (!OperatingSystem.IsWindows() && !OperatingSystem.IsAndroid())
                    device = GetService(typeof(IGpuDevice)) as IGpuResourceDevice;
                if (device is not null) backend = GetService(typeof(IShaderBackend)) as IShaderBackend;
                checkedDevice = true;
            }
            if (device is not null && backend is not null && ctx.GpuSurface(new GroupOptions { Key = this, Bounds = Frame, HasUpdates = true }))
            {
                ReportFrame("GPU");
                return;
            }

            if (image is null && GetService(typeof(IImage)) is IImage nextImage)
            {
                nextImage.LoadPixels(GridAtlas.Width, GridAtlas.Height, atlas.Pixels);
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
                ReportFrame(device is null ? "canvas (no GPU device)" : "canvas (GPU surface unavailable)");
            }
            finally { ctx.Restore(); }
        }

        private void ReportFrame(string backendName)
        {
            if (!reportFirstFrame) return;
            reportFirstFrame = false;
            Console.Error.WriteLine($"GPU spreadsheet frame: {backendName}");
        }

        private double OffsetX => x - (double)geometry!.FirstColumn * GridGeometry.CellWidth;
        private double OffsetY => y - (double)geometry!.FirstRow * GridGeometry.CellHeight;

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
