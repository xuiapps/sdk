using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using Xui.Core.Canvas;
using Xui.Core.Math2D;

namespace Xui.Runtime.Software.Font;

/// <summary>
/// A parsed TrueType glyph. This is a lightweight, stack-only view into raw glyph data.
/// </summary>
public ref struct GlyphShape
{
    private readonly ReadOnlySpan<byte> _data;
    private readonly GlyfTable? table;

    /// <summary>
    /// Gets the unscaled bounding box of the glyph in font units.
    /// </summary>
    public GlyphBound Bounds
    {
        get
        {
            short xMin = BinaryPrimitives.ReadInt16BigEndian(_data.Slice(2, 2));
            short yMin = BinaryPrimitives.ReadInt16BigEndian(_data.Slice(4, 2));
            short xMax = BinaryPrimitives.ReadInt16BigEndian(_data.Slice(6, 2));
            short yMax = BinaryPrimitives.ReadInt16BigEndian(_data.Slice(8, 2));

            return new GlyphBound(xMin, yMin, xMax, yMax);
        }
    }

    public GlyphShape(ReadOnlySpan<byte> data) : this(data, null) { }

    internal GlyphShape(ReadOnlySpan<byte> data, GlyfTable? table)
    {
        _data = data;
        this.table = table;
    }

    public void Visit(IGlyphPathBuilder builder)
    {
        var points = new List<OutlinePoint>();
        var ends = new List<int>();
        int components = 0;
        Expand(points, ends, 0, ref components);
        int start = 0;
        foreach (int end in ends)
        {
            var first = points[start];
            var last = points[end];
            var origin = first.OnCurve ? first.Position : last.OnCurve ? last.Position :
                Point.Lerp(first.Position, last.Position, (nfloat)0.5);
            builder.MoveTo(origin);
            Point? control = null;
            for (int i = first.OnCurve ? start + 1 : start; i <= end; i++)
            {
                var point = points[i];
                if (control is { } cp)
                    builder.CurveTo(cp, point.OnCurve ? point.Position : Point.Lerp(cp, point.Position, (nfloat)0.5));
                else if (point.OnCurve) builder.LineTo(point.Position);
                control = point.OnCurve ? null : point.Position;
            }
            if (control is { } final) builder.CurveTo(final, origin);
            builder.ClosePath();
            start = end + 1;
        }
    }

    private readonly record struct OutlinePoint(Point Position, bool OnCurve);

    private void Expand(List<OutlinePoint> points, List<int> ends, int depth, ref int components)
    {
        if (depth > 32 || ++components > 65535) throw new InvalidDataException("Invalid composite glyph.");
        int numberOfContours = BinaryPrimitives.ReadInt16BigEndian(_data);
        if (numberOfContours < 0)
        {
            ExpandComponents(points, ends, depth, ref components);
            return;
        }
        if (numberOfContours == 0) return;
        int instructionOffset = 10 + numberOfContours * 2;
        ushort instructionLength = BinaryPrimitives.ReadUInt16BigEndian(_data.Slice(instructionOffset, 2));
        int flagsOffset = instructionOffset + 2 + instructionLength;

        int lastEndPtOffset = 10 + (numberOfContours - 1) * 2;
        int pointCount = BinaryPrimitives.ReadUInt16BigEndian(_data.Slice(lastEndPtOffset, 2)) + 1;

        if (points.Count > 65536 - pointCount) throw new InvalidDataException("Too many glyph points.");
        CalculateCoordinateByteSizes(_data, flagsOffset, pointCount, out int flagsByteLen, out int xCoordBytes, out int yCoordBytes);
        int xCoordOffset = flagsOffset + flagsByteLen;
        int yCoordOffset = xCoordOffset + xCoordBytes;

        int pointIndex = 0;
        var flagReader = new FlagReader(_data, flagsOffset);
        var pointDecoder = new PointDecoder(_data, xCoordOffset, yCoordOffset);
        for (int contourIndex = 0; contourIndex < numberOfContours; contourIndex++)
        {
            var contourEnd = BinaryPrimitives.ReadUInt16BigEndian(_data.Slice(10 + contourIndex * 2, 2));

            for (; pointIndex <= contourEnd; pointIndex++)
            {
                byte flag = flagReader.Next();
                var point = pointDecoder.Next(flag);
                points.Add(new(new Point(point.X, -point.Y), (flag & (byte)Flags.OnCurve) != 0));
            }
            ends.Add(points.Count - 1);
        }
    }

    private void ExpandComponents(List<OutlinePoint> points, List<int> ends, int depth, ref int components)
    {
        if (table is null) throw new InvalidDataException("Composite outline requires its glyph table.");
        int cursor = 10, parentStart = points.Count;
        ushort flags;
        do
        {
            flags = BinaryPrimitives.ReadUInt16BigEndian(_data[cursor..]);
            int id = BinaryPrimitives.ReadUInt16BigEndian(_data[(cursor + 2)..]);
            cursor += 4;
            bool offset = (flags & 2) != 0;
            int x = ReadArgument(ref cursor, flags, offset);
            int y = ReadArgument(ref cursor, flags, offset);
            nfloat a = 1, b = 0, c = 0, d = 1;
            if ((flags & 8) != 0) a = d = ReadScale(ref cursor);
            else if ((flags & 64) != 0) { a = ReadScale(ref cursor); d = ReadScale(ref cursor); }
            else if ((flags & 128) != 0)
            {
                a = ReadScale(ref cursor); b = -ReadScale(ref cursor);
                c = -ReadScale(ref cursor); d = ReadScale(ref cursor);
            }
            int componentStart = points.Count;
            if (!table.TryGetGlyph(id, out var glyph)) continue;
            glyph.Expand(points, ends, depth + 1, ref components);
            var matrix = new AffineTransform(a, b, c, d, 0, 0);
            Vector translation;
            if (offset)
            {
                translation = (x, -y);
                if ((flags & 0x0800) != 0) translation = matrix * translation;
            }
            else
            {
                if (parentStart + x >= componentStart || componentStart + y >= points.Count)
                    throw new InvalidDataException("Invalid composite attachment points.");
                translation = points[parentStart + x].Position - matrix * points[componentStart + y].Position;
            }
            for (int i = componentStart; i < points.Count; i++)
                points[i] = points[i] with { Position = matrix * points[i].Position + translation };
        } while ((flags & 32) != 0);
    }

    private int ReadArgument(ref int cursor, ushort flags, bool signed)
    {
        if ((flags & 1) == 0) return signed ? (sbyte)_data[cursor++] : _data[cursor++];
        var word = BinaryPrimitives.ReadUInt16BigEndian(_data[cursor..]);
        cursor += 2;
        return signed ? (short)word : word;
    }

    private nfloat ReadScale(ref int cursor)
    {
        var value = BinaryPrimitives.ReadInt16BigEndian(_data[cursor..]);
        cursor += 2;
        return value / (nfloat)16384;
    }

    private static void CalculateCoordinateByteSizes(
        ReadOnlySpan<byte> data, int flagsOffset, int pointCount,
        out int flagsByteLength, out int xByteLength, out int yByteLength)
    {

        int cursor = flagsOffset;
        int flagsRead = 0;

        flagsByteLength = 0;
        xByteLength = 0;
        yByteLength = 0;

        while (flagsRead < pointCount && cursor < data.Length)
        {
            byte flag = data[cursor++];
            flagsByteLength++;

            int repeatCount = 1;
            if ((flag & (byte)Flags.RepeatFlag) != 0)
            {
                if (cursor >= data.Length)
                    break;

                repeatCount = data[cursor++] + 1;
                flagsByteLength++;
            }

            for (int i = 0; i < repeatCount && flagsRead < pointCount; i++, flagsRead++)
            {
                if ((flag & (byte)Flags.XShortVector) != 0)
                    xByteLength += 1;
                else if ((flag & (byte)Flags.XSameOrPositive) == 0)
                    xByteLength += 2;

                if ((flag & (byte)Flags.YShortVector) != 0)
                    yByteLength += 1;
                else if ((flag & (byte)Flags.YSameOrPositive) == 0)
                    yByteLength += 2;
            }
        }
    }

    public struct GlyphBound
    {
        public short XMin;
        public short YMin;
        public short XMax;
        public short YMax;

        public GlyphBound(short xMin, short yMin, short xMax, short yMax)
        {
            this.XMin = xMin;
            this.YMin = yMin;
            this.XMax = xMax;
            this.YMax = yMax;
        }
    }

    private ref struct FlagReader
    {
        private ReadOnlySpan<byte> _data;
        private int _cursor;
        private byte _currentFlag;
        private int _repeatCount;

        public FlagReader(ReadOnlySpan<byte> data, int start)
        {
            _data = data;
            _cursor = start;
            _currentFlag = 0;
            _repeatCount = 0;
        }

        public byte Next()
        {
            if (_repeatCount > 0)
            {
                _repeatCount--;
                return _currentFlag;
            }

            if (_cursor >= _data.Length)
                return 0; // or throw?

            _currentFlag = _data[_cursor++];

            if ((_currentFlag & (byte)Flags.RepeatFlag) != 0)
            {
                if (_cursor < _data.Length)
                    _repeatCount = _data[_cursor++];
            }

            return _currentFlag;
        }

        public int Cursor => _cursor; // to update x/y offset base later
    }

    /// <summary>
    /// Flags used in TrueType glyph data to describe point format and compression.
    /// These are defined per-point and may be repeated using run-length encoding.
    /// </summary>
    [Flags]
    enum Flags : byte
    {
        /// <summary>
        /// If set, the point is on the curve.
        /// If not set, the point is an off-curve control point (used in quadratic Bézier curves).
        /// </summary>
        OnCurve = 1 << 0,

        /// <summary>
        /// If set, the X-coordinate is stored as a 1-byte unsigned delta.
        /// If not set, the X-coordinate is stored as a 2-byte signed delta (unless skipped).
        /// </summary>
        XShortVector = 1 << 1,

        /// <summary>
        /// If set, the Y-coordinate is stored as a 1-byte unsigned delta.
        /// If not set, the Y-coordinate is stored as a 2-byte signed delta (unless skipped).
        /// </summary>
        YShortVector = 1 << 2,

        /// <summary>
        /// If set, the next byte specifies how many times to repeat this flag.
        /// Used for run-length encoding of flags to reduce size.
        /// </summary>
        RepeatFlag = 1 << 3,

        /// <summary>
        /// Interprets the X-coordinate delta:
        /// - If XShortVector is set:
        ///   - If this bit is set, the delta is positive.
        ///   - If not set, the delta is negative.
        /// - If XShortVector is not set:
        ///   - If this bit is set, no delta is stored (X is same as previous).
        ///   - If not set, a 2-byte signed delta follows.
        /// </summary>
        XSameOrPositive = 1 << 4,

        /// <summary>
        /// Interprets the Y-coordinate delta:
        /// - If YShortVector is set:
        ///   - If this bit is set, the delta is positive.
        ///   - If not set, the delta is negative.
        /// - If YShortVector is not set:
        ///   - If this bit is set, no delta is stored (Y is same as previous).
        ///   - If not set, a 2-byte signed delta follows.
        /// </summary>
        YSameOrPositive = 1 << 5
    }

    private ref struct PointDecoder
    {
        private ReadOnlySpan<byte> _data;
        private int _xOffset;
        private int _yOffset;
        private int _absX;
        private int _absY;

        public PointDecoder(ReadOnlySpan<byte> data, int xStart, int yStart)
        {
            _data = data;
            _xOffset = xStart;
            _yOffset = yStart;
            _absX = 0;
            _absY = 0;
        }

        public Point Next(byte flag)
        {
            int dx = 0;
            int dy = 0;

            // Decode X
            if ((flag & (byte)Flags.XShortVector) != 0)
            {
                byte b = _data[_xOffset++];
                dx = (flag & (byte)Flags.XSameOrPositive) != 0 ? b : -b;
            }
            else if ((flag & (byte)Flags.XSameOrPositive) == 0)
            {
                dx = BinaryPrimitives.ReadInt16BigEndian(_data.Slice(_xOffset, 2));
                _xOffset += 2;
            }

            // Decode Y
            if ((flag & (byte)Flags.YShortVector) != 0)
            {
                byte b = _data[_yOffset++];
                dy = (flag & (byte)Flags.YSameOrPositive) != 0 ? b : -b;
            }
            else if ((flag & (byte)Flags.YSameOrPositive) == 0)
            {
                dy = BinaryPrimitives.ReadInt16BigEndian(_data.Slice(_yOffset, 2));
                _yOffset += 2;
            }

            _absX += dx;
            _absY += dy;

            return new Point(_absX, _absY);
        }
    }
}
