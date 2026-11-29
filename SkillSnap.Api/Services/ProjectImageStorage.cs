using Azure;
using Azure.Core;
using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace SkillSnap.Api.Services;

public sealed class ProjectImageStorage
{
    private readonly BlobContainerClient? _containerClient;
    private readonly string? _localUploadsDirectory;

    public ProjectImageStorage(
        IConfiguration configuration,
        IWebHostEnvironment environment,
        ILogger<ProjectImageStorage> logger)
    {
        var provider = configuration["Storage:Provider"]
            ?? (environment.IsDevelopment() ? "Local" : "AzureBlob");

        if (string.Equals(provider, "Local", StringComparison.OrdinalIgnoreCase))
        {
            var webRootPath = environment.WebRootPath
                ?? Path.Combine(environment.ContentRootPath, "wwwroot");
            _localUploadsDirectory = configuration["Storage:LocalDirectory"]
                ?? Path.Combine(webRootPath, "uploads");
            Directory.CreateDirectory(_localUploadsDirectory);
            logger.LogInformation("Project images are stored locally in {Directory}", _localUploadsDirectory);
            return;
        }

        if (!string.Equals(provider, "AzureBlob", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Unsupported Storage:Provider '{provider}'. Use 'Local' or 'AzureBlob'.");
        }

        var containerName = configuration["Storage:ContainerName"] ?? "project-images";
        var blobServiceUri = configuration["Storage:BlobServiceUri"];
        if (!Uri.TryCreate(blobServiceUri, UriKind.Absolute, out var serviceUri))
        {
            throw new InvalidOperationException(
                "Azure Blob Storage is selected, but Storage:BlobServiceUri is not configured.");
        }

        TokenCredential credential = environment.IsDevelopment()
            ? new AzureCliCredential()
            : new DefaultAzureCredential();
        _containerClient = new BlobServiceClient(serviceUri, credential)
            .GetBlobContainerClient(containerName);
        logger.LogInformation("Project images are stored in Azure Blob container {Container}", containerName);
    }

    public async Task SaveAsync(
        string fileName,
        Stream content,
        string contentType,
        CancellationToken cancellationToken)
    {
        if (_containerClient is not null)
        {
            await _containerClient.CreateIfNotExistsAsync(
                cancellationToken: cancellationToken);
            await _containerClient.GetBlobClient(fileName).UploadAsync(
                content,
                new BlobUploadOptions
                {
                    HttpHeaders = new BlobHttpHeaders { ContentType = contentType }
                },
                cancellationToken);
            return;
        }

        var imagePath = Path.Combine(_localUploadsDirectory!, fileName);
        await using var destination = new FileStream(
            imagePath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None);
        await content.CopyToAsync(destination, cancellationToken);
    }

    public async Task<Stream?> OpenReadAsync(string fileName, CancellationToken cancellationToken)
    {
        if (_containerClient is not null)
        {
            try
            {
                var download = await _containerClient.GetBlobClient(fileName)
                    .DownloadStreamingAsync(cancellationToken: cancellationToken);
                return download.Value.Content;
            }
            catch (RequestFailedException exception) when (exception.Status == 404)
            {
                return null;
            }
        }

        var imagePath = Path.Combine(_localUploadsDirectory!, fileName);
        try
        {
            return new FileStream(imagePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
    }
}
