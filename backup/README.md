# Database Backup & Recovery

## How It Works

A GitHub Actions workflow runs daily at 03:00 UTC, dumping the Fly Postgres database, encrypting it (GPG, AES-256) and uploading it to a dedicated Cloudflare R2 bucket. Each run downloads the stored copy, decrypts it and compares it with the original before old backups are pruned.

The backup covers the database only. Product photos are in a separate R2 bucket.

**Retention:**
- 7 daily backups
- 4 weekly backups (Sundays)

**RPO:** 24 hours (worst case, you lose one day of data)
**RTO:** ~15 minutes (download backup + restore)

## Setup (One-Time)

### 1. Create an R2 backup bucket

In the Cloudflare dashboard, create a new R2 bucket called `eden-relics-backups`.

### 2. Create R2 API credentials

In Cloudflare R2 > Manage R2 API Tokens, create a token with **Object Read & Write** permission scoped to the `eden-relics-backups` bucket.

### 3. Get the database connection string

Use the same `DATABASE_URL` as the API. The database has **no public address**: the workflow opens a tunnel with `flyctl proxy` and swaps the host for `localhost`, so only the login and database name in the URL matter.

### 4. Add GitHub secrets

Go to your repo Settings > Secrets and variables > Actions, and add:

| Secret | Value |
|--------|-------|
| `DATABASE_URL` | Same connection string as the API |
| `FLY_API_TOKEN` | Fly token that can reach `eden-relics-db` |
| `BACKUP_PASSPHRASE` | Encrypts the backups. **Also keep it in the password manager: if it is lost, the backups can't be opened** |
| `R2_ENDPOINT` | `https://<accountId>.r2.cloudflarestorage.com` |
| `R2_BACKUP_ACCESS_KEY_ID` | R2 API token access key |
| `R2_BACKUP_SECRET_ACCESS_KEY` | R2 API token secret key |
| `R2_BACKUP_BUCKET` | `eden-relics-backups` |

### 5. Test manually

Go to Actions > Daily Database Backup > Run workflow. Check that it completes successfully **and that the stored file is several MB**, not a few bytes.

## Restore

### Download a backup

```bash
# List available backups
aws s3 ls s3://eden-relics-backups/daily/ \
  --endpoint-url https://<accountId>.r2.cloudflarestorage.com

# Download the latest
aws s3 cp s3://eden-relics-backups/daily/edenrelics_YYYYMMDD_HHMMSS.sql.gz.gpg . \
  --endpoint-url https://<accountId>.r2.cloudflarestorage.com
```

The file can also be downloaded from the Cloudflare dashboard (R2 > the backups bucket > `daily`).

### Decrypt it

Asks for the passphrase from the password manager. Backups up to 23 December 2026 end in `.sql.gz` and aren't encrypted, so skip this step for those.

```bash
gpg --output edenrelics.sql.gz --decrypt edenrelics_YYYYMMDD_HHMMSS.sql.gz.gpg
```

### Restore to a fresh database

The backup creates every table itself, so restore into an **empty** database, never over the live one.

```bash
# Create a new Fly Postgres cluster and note the login it prints
fly postgres create --name eden-relics-db-recovery --region ams

# Open a tunnel to it and leave it running in another terminal
fly proxy 15432:5432 -a eden-relics-db-recovery

# Create the empty database, then restore (restore.sh decrypts .gpg files itself)
psql "postgres://postgres:PASSWORD@localhost:15432/postgres?sslmode=disable" -c 'CREATE DATABASE eden_relics_api'
./restore.sh edenrelics_YYYYMMDD_HHMMSS.sql.gz.gpg "postgres://postgres:PASSWORD@localhost:15432/eden_relics_api?sslmode=disable"

# Point the app at the new database
fly secrets set DATABASE_URL="..." -a eden-relics-api
```

## Disaster Recovery Plan

| Scenario | Action | RTO | RPO |
|----------|--------|-----|-----|
| Accidental data deletion | Restore from latest daily backup | 15 min | 24 hours |
| Fly Postgres failure | Create new cluster + restore from R2 | 30 min | 24 hours |
| Fly region outage | Deploy to new region + restore from R2 | 1 hour | 24 hours |
| R2 bucket deleted | Backups lost, but Fly volumes may still exist | N/A | N/A |
| Complete infrastructure loss | Redeploy from Git + restore DB from R2 | 2 hours | 24 hours |
