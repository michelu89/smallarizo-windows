namespace Smallarizo.Imaging;

internal sealed record Candidate(byte[] Data, double? Quality, double? Ssim, double Scale);
