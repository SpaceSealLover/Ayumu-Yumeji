namespace Ayumu_Yumeji.Lcf;

public static class FileLimits
{
    public const int DefaultMapSide = 500, DefaultNames = 1_000_000, DefaultPictureSide = 16_384;
    public const long DefaultMapSquares = 4_000_000, DefaultMapPicturePixels = 80_000_000;

    public static int MapSide { get; set; } = DefaultMapSide;
    public static long MapSquares { get; set; } = DefaultMapSquares;
    public static int Names { get; set; } = DefaultNames;
    public static int PictureSide { get; set; } = DefaultPictureSide;
    public static long MapPicturePixels { get; set; } = DefaultMapPicturePixels;
}
