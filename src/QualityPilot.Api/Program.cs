using QualityPilot.Api.Endpoints;
using QualityPilot.Api.Services;
using QualityPilot.Application;
using QualityPilot.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddScoped<IPictureDataProcessor, PictureDataProcessor>();
builder.Services.AddScoped<IDocumentDataProcessor, DocumentDataProcessor>();
builder.Services.AddScoped<IPdfThumbnailRenderer, PdfiumPdfThumbnailRenderer>();
builder.Services.AddScoped<ITextThumbnailRenderer, SkiaTextThumbnailRenderer>();
builder.Services.AddScoped<IDocxThumbnailRenderer, OpenXmlDocxThumbnailRenderer>();

builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
        policy.WithOrigins("https://agreeable-forest-02d8d5810.8.azurestaticapps.net")
              .WithMethods("GET", "POST", "PUT", "DELETE")
              .AllowAnyHeader());
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger(options => options.RouteTemplate = "openapi/{documentName}.json");
}

app.UseHttpsRedirection();

app.UseHttpsRedirection();
app.UseCors("Frontend");
app.MapProductEndpoints();
app.MapProductPartEndpoints();
app.MapApprovalEndpoints();
app.MapDocumentEndpoints();
app.MapPictureEndpoints();
app.MapProductAttachmentEndpoints();
app.MapProductPartAttachmentEndpoints();

app.Run();
