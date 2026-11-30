# SkillSnapProject
A Coursera Capstone project

## Project image storage

The API stores image uploads locally during Development by default. In non-development environments, it expects Azure Blob Storage to be configured. Images are served through the API at `/uploads/{fileName}`; the blob container can remain private.

Set these application settings to use Azure Blob Storage:

- `Storage__Provider=AzureBlob`
- `Storage__BlobServiceUri=https://<storage-account>.blob.core.windows.net/`
- `Storage__ContainerName=project-images` (optional; this is the default)

In Development, the API uses `AzureCliCredential`; sign in with `az login` and grant your account the **Storage Blob Data Contributor** role on the storage account. In hosted environments, it uses `DefaultAzureCredential`; enable a managed identity where supported, or configure a service principal through `AZURE_TENANT_ID`, `AZURE_CLIENT_ID`, and `AZURE_CLIENT_SECRET` (as with Render). Grant that identity the same role. Shared-key authentication is not used.

To explicitly keep using local disk, set `Storage__Provider=Local`. Existing image files must be copied into the new blob container before their old image URLs will work across machines.

## Deploy to Render

The root `render.yaml` deploys the Blazor client and API together as one Docker web service. The API serves the client from the same origin, applies EF Core migrations at startup, and uses a Render persistent disk for SQLite.

1. Push the deployment files to the GitHub branch you want Render to deploy.
2. In Render, create a **Blueprint** from the repository and apply `render.yaml`. The service uses a paid compute plan because Render persistent disks aren't available on free web services.
3. Create an Azure service principal for the Render API and grant it **Storage Blob Data Contributor** on the storage account. Provide `AZURE_TENANT_ID`, `AZURE_CLIENT_ID`, and `AZURE_CLIENT_SECRET` in the Render environment. The Blob service URI and container are preconfigured for the existing `project-images` container.
4. Wait for the service to become live, then register your account. Add `BootstrapAdmin__Email` in the Render environment with that account's email and restart the service to grant it the Admin role.
5. Test login, project management, enrollments, and image uploads at the Render service URL.

The SQLite database is stored at `/var/data/skillsnap.db` on the persistent disk. The service must remain a single instance; Render disks aren't shared between instances. Keep a separate database backup before making production schema changes. The seed endpoint is disabled outside Development.
