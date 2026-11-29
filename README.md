# SkillSnapProject
A Coursera Capstone project

## Project image storage

The API stores image uploads locally during Development by default. In non-development environments, it expects Azure Blob Storage to be configured. Images are served through the API at `/uploads/{fileName}`; the blob container can remain private.

Set these application settings to use Azure Blob Storage:

- `Storage__Provider=AzureBlob`
- `Storage__BlobServiceUri=https://<storage-account>.blob.core.windows.net/`
- `Storage__ContainerName=project-images` (optional; this is the default)

In Development, the API uses `AzureCliCredential`; sign in with `az login` and grant your account the **Storage Blob Data Contributor** role on the storage account. In hosted environments, it uses `DefaultAzureCredential`, so enable a managed identity and grant it the same role. Shared-key authentication is not used.

To explicitly keep using local disk, set `Storage__Provider=Local`. Existing image files must be copied into the new blob container before their old image URLs will work across machines.
