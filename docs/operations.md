# Install on the home desktop

Use a desktop that can stay awake, restart Docker after boot and run Linux containers with Docker Compose v2. Check free disk space, memory, local DNS and the backup destination first. Test locally with fictional data before enrolling family devices. No cloud account is required for the board.

## 1. Prepare the host

Clone the repository on the server. In the project directory, create a private `.env` file readable only by the operator. Replace every value below. Generate a different random 32-byte hex string for each key and password, for example with `openssl rand -hex 32` or a password manager. Use `[guid]::NewGuid()` in PowerShell or `uuidgen` for the permanent home ID.

```dotenv
HOME_ID=<permanent-uuid>
OWNER_PIN=<6-to-16-random-digits>
PAIR_KEY=<random-hex>
DB_PASSWORD=<different-random-hex>
REDIS_PASSWORD=<different-random-hex>
HOME_HOST=homeflow.home.arpa
LAN_IP=127.0.0.1
```

Keep `DEMO` unset. Keep an encrypted copy of your secrets and home ID separately. A different ID selects a different household. The first database initialization creates **Admin** with the supplied PIN. Change that PIN in the app. Changing the environment value later does not reset the database PIN.

```sh
docker compose up --build -d
docker compose ps
curl -fsS http://127.0.0.1:5080/health
```

Open the loopback address on the desktop and pair with `PAIR_KEY`. Check the time zone, create profiles, give trusted adults separate PINs, set dimming hours and choose a household goal. Rotation, completion review and finances start disabled. Clear outstanding reviews before disabling approvals. Disabling finances preserves its records.

## 2. Connect the tablet and phone

1. Reserve a private IPv4 address for the desktop. Map `HOME_HOST` to it in local DNS. Change `LAN_IP` to that address and run `docker compose up -d gateway`. Limit inbound TCP 8443 to trusted home devices. Keep ports 5080 and 5081 on loopback. Leave PostgreSQL and Redis unexposed.
2. Export the public Caddy CA certificate with `docker compose cp gateway:/data/caddy/pki/authorities/local/root.crt ./data/homeflow-root.crt` after creating the local `data` directory. Verify its fingerprint in person and install the public certificate only on trusted devices. Protect the Caddy volume and never distribute its private key.
3. Browse to `https://homeflow.home.arpa:8443` and verify the secure connection. Pair each device, add the app to its home screen and check the tablet in landscape at mounting distance. Dimming and blanking affect the page. Set Android screen and power policies separately.
4. Add milk on the tablet, open the list on the phone, disconnect the phone, check off milk and return to Wi-Fi. Verify the last sync time and a single purchase. A private browser or eviction of site data can lose unsynced changes. Clear site storage when retiring a device. The offline list remains on that device until cleared.
5. Test recovery after a host reboot. Enable Docker startup on the target OS. Containers use `unless-stopped`. A replaced app container can require re-pairing as device cookies use the container's data protection keys. For a lost device, rotate the pairing key and recreate the app container to invalidate the original key ring.

## 3. Back up before real use

Add the following private settings. Use an independent physical disk if possible. The optional rclone directory must contain a writable `rclone.conf`, accessible only to the operator. Configure a Google Drive remote named `drive` using `rclone config` outside the repository, then enable the remote line below. Leave it empty for local-only backups.

```dotenv
BACKUP_KEY=<separate-long-random-hex>
BACKUP_PATH=./data/backups
RCLONE_PATH=./data/config
DRIVE_REMOTE=
# DRIVE_REMOTE=drive:homeflow
```

```sh
docker compose --profile backup up --build -d
docker compose logs --tail 30 backups
docker compose --profile backup exec -T backups restic -r /backup/repo snapshots
```

The worker dumps PostgreSQL to temporary memory, encrypts the dump with restic, then copies snapshots to a second encrypted repository when enabled. The dump includes PIN hashes, settings, photos and the ledger. It excludes environment secrets, Caddy keys, Redis reminder markers and rclone credentials. Store these configuration secrets and the recovery key independently. Allow enough memory for the full compressed dump.

The first backup runs on startup and then once per UTC day with a 30-minute retry cycle. Retention is 14 daily and 8 weekly snapshots. Check local and Drive timestamps separately in the protected view. Verify remote snapshots independently with `docker compose --profile backup exec -T backups restic -r rclone:drive:homeflow snapshots`.

### Rehearse a restore

Run the following in Bash with binary-safe pipes. Use an unused database name. Keep the restored database isolated from running applications and outgoing integrations.

```sh
set -eo pipefail
docker compose exec -T db createdb -U homeflow recovery
docker compose --profile backup exec -T backups restic -r /backup/repo dump latest /scratch/household.dump |
  docker compose exec -T db pg_restore -U homeflow -d recovery --exit-on-error
docker compose exec -T db psql -U homeflow -d recovery -c "SELECT id,revision,changed_at FROM homes"
docker compose exec -T db psql -U homeflow -d recovery -c "SELECT count(*) FROM photos"
```

For remote recovery change the restic repository to `rclone:drive:homeflow`. Inspect a known card, its photo, a purchase and the next service date in an isolated copy with messaging and automation disabled. Repeat after upgrades and periodically. CI runs the same recovery with synthetic data and [checks the relationships](../tools/recovery.sql).

## 4. Upgrade or move hosts

Record the running Git commit, check recent backups, keep a copy of configuration and test the new commit against an isolated restore. Rebuild with `docker compose --profile backup up --build -d`, verify health, pair if needed, then test a reversible board change. Keep the previous volumes until acceptance. Never use `down -v` on the home installation.

For rollback, stop writes, redeploy the previous known-good commit with compatible data and verify health. If storage changed, restore into a separate clean database on an isolated stack, preserve `HOME_ID`, verify contents and switch traffic only after validation. Disable outbound reminders during recovery to avoid duplicates. The [architecture guide](architecture.md) describes the private cloud migration path.
