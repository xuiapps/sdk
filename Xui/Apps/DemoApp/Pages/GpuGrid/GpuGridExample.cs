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
    public GpuGridExample() { Title = "GPU spreadsheet"; Content = new Sheet(); }
    private sealed class Sheet : View, IGpuSurface2DContent
    {
        private readonly GridRenderer renderer = new();
        private Task<GridAtlas>? preparation;
        private GridGeometry? geometry;
        private IGpuResourceDevice? device;
        private IShaderBackend? backend;
        private IImage? image;
        private bool checkedDevice, running;
        private bool reportFirstFrame = OperatingSystem.IsMacOS() &&
            Environment.GetCommandLineArgs().Contains("--gpu-spreadsheet");
        private double x, y;
        private int pointer = -1;
        private Point last;

        public Sheet() => Id = "GpuGrid.Sheet";
        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            preparation ??= GridAtlas.Prepare();
            return base.MeasureCore(available, context);
        }

        protected override void OnActivate()
        {
            base.OnActivate();
            running = GetService(typeof(IDeviceInfo)) is not IDeviceInfo { PrefersReducedMotion: true };
            RequestAnimationFrame();
        }

        protected override void AnimateCore(TimeSpan previous, TimeSpan current)
        {
            if (preparation is null || !preparation.IsCompleted) { RequestAnimationFrame(); return; }
            if (geometry is null) InvalidateRender();
            if (!running) return;
            Pan(0, 180 * Math.Clamp((current - previous).TotalSeconds, 0, 0.1));
            RequestAnimationFrame();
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
            int col = (int)(x / GridGeometry.CellWidth), row = (int)(y / GridGeometry.CellHeight);
            col -= col % GridGeometry.BlockColumns;
            row -= row % GridGeometry.BlockRows;
            int cols = checked((int)Math.Ceiling(Frame.Width / GridGeometry.CellWidth) + GridGeometry.BlockColumns);
            int rows = checked((int)Math.Ceiling(Frame.Height / GridGeometry.CellHeight) + GridGeometry.BlockRows);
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

        private double OffsetX => x % (GridGeometry.CellWidth * GridGeometry.BlockColumns);
        private double OffsetY => y % (GridGeometry.CellHeight * GridGeometry.BlockRows);

        void IGpuSurfaceContent.Render(IGpuRenderTarget target) => renderer.Render(device!, backend!, target,
            preparation!.GetAwaiter().GetResult(), geometry!, (float)Frame.Width, (float)Frame.Height, (float)OffsetX, (float)OffsetY);

        private void Pan(double dx, double dy)
        {
            x = Math.Clamp(x + dx, 0, 1_000_000_000d * GridGeometry.CellWidth);
            y = Math.Clamp(y + dy, 0, 1_000_000_000d * GridGeometry.CellHeight);
            InvalidateRender();
        }

        public override void OnScrollWheel(ref ScrollWheelEventRef e)
        {
            running = false; Pan(-e.Delta.X, -e.Delta.Y); e.Handled = true;
        }

        public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
        {
            if (phase != EventPhase.Bubble) return;
            if (pointer == -1 && e.Type == PointerEventType.Down)
            {
                running = false; pointer = e.PointerId; last = e.State.Position;
                CapturePointer(pointer, PointerGestures.Drag);
            }
            else if (e.PointerId == pointer)
            {
                if (e.Type == PointerEventType.Move)
                {
                    var delta = last - e.State.Position; last = e.State.Position; Pan(delta.X, delta.Y);
                }
                else if (e.Type is PointerEventType.Up or PointerEventType.Cancel or PointerEventType.LostCapture)
                {
                    pointer = -1;
                    if (e.Type != PointerEventType.LostCapture) ReleasePointer(e.PointerId);
                }
            }
        }

        protected override void OnDeactivate()
        {
            running = false;
            if (pointer >= 0) { int id = pointer; pointer = -1; ReleasePointer(id); }
            renderer.Dispose(); geometry = null; device = null; backend = null; checkedDevice = false;
            (image as IDisposable)?.Dispose(); image = null;
            base.OnDeactivate();
        }
    }
}
