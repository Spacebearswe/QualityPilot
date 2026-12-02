namespace QualityPilot.Api.Services;

public interface IPdfThumbnailRenderer
{
    byte[] RenderFirstPagePng(byte[] pdfBytes);
}
