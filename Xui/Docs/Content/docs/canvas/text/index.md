# Draw and measure text

Place a label on its alphabetic baseline and show the measured area behind it. Tap to change the font size; the measured width and font height update with the text.

Text coordinates are not automatically the top-left corner of the visible letters. Alignment and baseline settings determine how the drawing origin relates to the text.

[Inspect text metrics](../../../../../Apps/DemoApp/Docs/Canvas/Text/TextMeasureView.cs#TextMeasureView)

## Measure with the font you will draw

Call `SetFont` before `MeasureText`. The returned metrics depend on the font family, size, weight, and the text. Then draw with that same font. Measuring at one size and drawing at another makes centering and hit testing wrong.

`metrics.Size.Width` is the advance width: the distance the text consumes along the line. The example subtracts half that width from the frame's center to center a left-aligned line. It sets `TextAlign.Left` explicitly so no previous alignment changes that calculation.

The pink line is the alphabetic baseline. Ascenders extend above it and descenders extend below it. The tinted rectangle uses `FontBoundingBoxAscent` and `Font.Height`; it describes a font-based line area, not the exact ink outline of these particular characters.

Use the line-specific metrics when your job depends on the actual glyph bounds. Advance width, font line height, and visible ink bounds answer different questions; avoid treating them as interchangeable rectangles.

## Choose the alignment for the job

For a centered button caption, `TextAlign.Center` with `TextBaseline.Middle` is often the direct expression of the intent. For a row of labels that must share a reading baseline, use `Alphabetic` and the same baseline Y coordinate.

Keep font loading consistent across measurement and rendering. The examples use bundled Inter. If the requested font is missing and a runtime substitutes another face, text can change width and line height. Test your actual assets and target platforms rather than relying on a font installed only on your development machine.

## Fit available width deliberately

`FillText` draws a line; it is not a paragraph layout engine. For ordinary page text, prefer `Label` and the surrounding layout. For custom Canvas labels, measure first and choose an explicit policy: wrap at valid text boundaries, elide, clip, or reduce size within a readable limit.

Do not cut arbitrary UTF-16 indices to implement wrapping or editing. A visible character can contain multiple code units, combining marks, or joined emoji. Text measurement alone does not provide the full editing model.

For a changing caption, update the state outside `RenderCore`. Invalidate measure if the caption affects the desired size, and invalidate rendering when the drawn result changes. A fixed-size instrument that only changes its text can often keep its layout unchanged.

## Format changing labels outside drawing

Keep a string field for a changing label and update it when its displayed value changes. Pass that string to `FillText` during rendering. This avoids formatting on every frame and works around the current browser runtime issue with the direct Canvas interpolated-string overload. The input [drag example](../../input/gestures/index.md) shows this pattern.
