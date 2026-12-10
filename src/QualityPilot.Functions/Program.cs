using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.Hosting;
using QualityPilot.Api.Services;
using QualityPilot.Application;
using QualityPilot.Functions.Security;
using QualityPilot.Infrastructure;

var builder = FunctionsApplication.CreateBuilder(args);
builder.ConfigureFunctionsWebApplication();
builder.UseMiddleware<ClientPrincipalAuthorizationMiddleware>();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddScoped<IPictureDataProcessor, PictureDataProcessor>();
builder.Services.AddScoped<IDocumentDataProcessor, DocumentDataProcessor>();
builder.Services.AddScoped<IPdfThumbnailRenderer, PdfiumPdfThumbnailRenderer>();
builder.Services.AddScoped<ITextThumbnailRenderer, SkiaTextThumbnailRenderer>();
builder.Services.AddScoped<IDocxThumbnailRenderer, OpenXmlDocxThumbnailRenderer>();
builder.Build().Run();
