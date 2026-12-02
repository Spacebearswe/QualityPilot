namespace QualityPilot.Api.Services;

public interface ITextThumbnailRenderer
{
    byte[] RenderPreviewPng(string textContent);
}
