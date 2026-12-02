namespace QualityPilot.Api.Services;

public interface IDocxThumbnailRenderer
{
    byte[] RenderPreviewPng(byte[] docxBytes);
}
