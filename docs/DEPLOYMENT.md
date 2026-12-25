# ModForge — Canlı Yayın (Deploy) Rehberi

ModForge, hem **Taşınabilir SQLite (Persistent Disk)** hem de **PostgreSQL 17 (Neon / Supabase / Render / Azure)** ile canlı ortama alınabilir.

## 1. Backend API (Render / Railway / Azure App Service)

### Seçenek A: Taşınabilir SQLite + Kalıcı Disk
Bulut platformunda `/app/App_Data` (veya `App_Data`) dizinine bir **Persistent Disk** bağlayın ve şu ortam değişkenlerini tanımlayın:
- `ASPNETCORE_ENVIRONMENT=Production`
- `Database__Provider=Sqlite`
- `Database__ConnectionString=Data Source=App_Data/modforge.db`
- `Database__AutoCreateSchema=true`
- `Database__SeedDemoData=true`
- `Storage__Provider=Local`
- `Storage__LocalBasePath=App_Data/storage`
- `Jwt__SigningKey=<en-az-32-karakter-guclu-gizli-anahtar>`
- `Security__HmacSigningKey=<en-az-32-karakter-hmac-anahtari>`
- `Cors__AllowedOrigins__0=https://<frontend-alan-adiniz>.vercel.app`
- `Seed__AdminEmail=admin@modforge.local`
- `Seed__AdminPassword=<guclu-admin-sifresi>`

### Seçenek B: Bulut PostgreSQL (Neon / Supabase)
- `Database__Provider=PostgreSql`
- `Database__ConnectionString=Host=...;Database=...;Username=...;Password=...;SSL Mode=Require`
- `Database__AutoCreateSchema=true`

### Çalıştırma Komutları
```bash
dotnet publish src/ModForge.Host.Api/ModForge.Host.Api.csproj -c Release -o ./publish
dotnet ./publish/ModForge.Host.Api.dll
```
Canlı OpenAPI/Scalar dokümantasyonu `/docs` (JSON: `/openapi/v1.json`), sağlık kontrolü `/health` uç noktasında yayınlanır.

---

## 2. Frontend Web (Vercel / Netlify)
1. GitHub reposunu Vercel'e bağlayın ve **Root Directory** olarak `web` seçin.
2. **Environment Variables** bölümüne ekleyin:
   - `NEXT_PUBLIC_API_BASE_URL=https://<backend-api-alan-adiniz>`
3. Build komutu otomatik olarak `npm run build` çalıştırır.
4. Canlı Frontend URL'sini Backend tarafındaki `Cors__AllowedOrigins__0` ayarına eklemeyi unutmayın.
