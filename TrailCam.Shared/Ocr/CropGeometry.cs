namespace TrailCam.Shared.Ocr;

public enum CropHandle { Move, New, TopLeft, Top, TopRight, Right, BottomRight, Bottom, BottomLeft, Left }

public static class CropGeometry
{
    public static CropRegion Clamp(CropRegion r, int width, int height)
    {
        if (width < 2 || height < 2) throw new ArgumentException("Frame is too small.");
        int w = Math.Clamp(r.Width, 2, width), h = Math.Clamp(r.Height, 2, height);
        return new(Math.Clamp(r.X, 0, width - w), Math.Clamp(r.Y, 0, height - h), w, h, r.Threshold);
    }

    public static CropRegion Drag(CropRegion initial, CropHandle handle, int startX, int startY,
        int endX, int endY, int width, int height)
    {
        if (width < 2 || height < 2) throw new ArgumentException("Frame is too small.");
        int dx = endX - startX, dy = endY - startY;
        var r = Clamp(initial, width, height);
        if (handle == CropHandle.New)
            return Clamp(new(Math.Min(startX, endX), Math.Min(startY, endY),
                Math.Max(2, Math.Abs(dx)), Math.Max(2, Math.Abs(dy)), initial.Threshold), width, height);
        if (handle == CropHandle.Move)
            return Clamp(r with { X = r.X + dx, Y = r.Y + dy }, width, height);

        int x = r.X, y = r.Y, right = x + r.Width, bottom = y + r.Height;
        if (handle is CropHandle.Left or CropHandle.TopLeft or CropHandle.BottomLeft)
            x = Math.Clamp(x + dx, 0, right - 2);
        if (handle is CropHandle.Right or CropHandle.TopRight or CropHandle.BottomRight)
            right = Math.Clamp(right + dx, x + 2, width);
        if (handle is CropHandle.Top or CropHandle.TopLeft or CropHandle.TopRight)
            y = Math.Clamp(y + dy, 0, bottom - 2);
        if (handle is CropHandle.Bottom or CropHandle.BottomLeft or CropHandle.BottomRight)
            bottom = Math.Clamp(bottom + dy, y + 2, height);
        return new(x, y, right - x, bottom - y, initial.Threshold);
    }
}
