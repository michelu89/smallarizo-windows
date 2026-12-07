namespace Smallarizo.Imaging.Tests;

public class RgbaImageTests
{
    [Fact]
    public void PremultipliedBgraSwapsChannelsAndScalesByAlpha()
    {
        var image = new RgbaImage(2, 1, [200, 100, 50, 255, 200, 100, 50, 0]);

        Assert.Equal([50, 100, 200, 255, 0, 0, 0, 0], image.ToPremultipliedBgra());
    }
}
