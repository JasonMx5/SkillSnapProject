# SkillSnapProject
A Coursera Capstone project

## Database

The API uses Neon PostgreSQL when `DATABASE_URL` is set. Locally, the API loads that value from the repository-root `.env.local` file created by the Neon CLI; in Render, configure `DATABASE_URL` as a secret environment variable using the pooled connection URI from Neon. The API converts the PostgreSQL URI to an Npgsql connection string and requires TLS.

When `DATABASE_URL` is not set, Development uses the existing SQLite database. SQLite and PostgreSQL have separate EF Core migration sets; create PostgreSQL migrations with:

```powershell
dotnet ef migrations add <MigrationName> --project SkillSnap.Api --startup-project SkillSnap.Api --context PostgresSkillSnapContext --output-dir Migrations\Postgres
```

The initial PostgreSQL migration creates the current schema but does not copy data from an existing SQLite database.

## Project image storage

The API stores image uploads locally during Development by default. In non-development environments, it expects Azure Blob Storage to be configured. Images are served through the API at `/uploads/{fileName}`; the blob container can remain private.

Set these application settings to use Azure Blob Storage:

- `Storage__Provider=AzureBlob`
- `Storage__BlobServiceUri=https://<storage-account>.blob.core.windows.net/`
- `Storage__ContainerName=project-images` (optional; this is the default)

In Development, the API uses `AzureCliCredential`; sign in with `az login` and grant your account the **Storage Blob Data Contributor** role on the storage account. In hosted environments, it uses `DefaultAzureCredential`; enable a managed identity where supported, or configure a service principal through `AZURE_TENANT_ID`, `AZURE_CLIENT_ID`, and `AZURE_CLIENT_SECRET` (as with Render). Grant that identity the same role. Shared-key authentication is not used.

To explicitly keep using local disk, set `Storage__Provider=Local`. Existing image files must be copied into the new blob container before their old image URLs will work across machines.

## Deploy to Render

The root `render.yaml` deploys the Blazor client and API together as one Docker web service. The API serves the client from the same origin and applies EF Core migrations at startup. PostgreSQL data is stored in Neon, not on Render's ephemeral filesystem.

1. Push the deployment files to the GitHub branch you want Render to deploy.
2. In Render, create or update a **Blueprint** from the repository and apply `render.yaml`. The service is configured to use Render's free web-service plan and does not attach a persistent disk.
3. Set `DATABASE_URL` in the Render service environment to the pooled PostgreSQL connection URI from the Neon production branch. Keep it secret; do not commit it. The API requires this setting in Production and applies the PostgreSQL migrations at startup.
4. Create an Azure service principal for the Render API and grant it **Storage Blob Data Contributor** on the storage account. Provide `AZURE_TENANT_ID`, `AZURE_CLIENT_ID`, and `AZURE_CLIENT_SECRET` in the Render environment. The Blob service URI and container are preconfigured for the existing `project-images` container.
5. Wait for the service to become live, then register your account. Add `BootstrapAdmin__Email` in the Render environment with that account's email and restart the service to grant it the Admin role.
6. Test login, project management, enrollments, and image uploads at the Render service URL.

The Neon database starts with the schema but no copy of existing SQLite records; export and import data separately if you need to preserve it. Project images use Azure Blob Storage, but private application documents are currently stored on the API filesystem and can still be lost on Render redeploys. The seed endpoint is disabled outside Development.
