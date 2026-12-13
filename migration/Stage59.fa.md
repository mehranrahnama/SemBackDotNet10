# مرحلهٔ ۵۹ — آزمون HTTP سیاست دسترسی مسیرهای غیرفعال کاربر و همسو

## تغییر و دلیل

پروژهٔ مستقل `Stage59PolicyBoundary` اضافه شد تا مشخص شود هفت مسیر غیرفعال فقط پس از تأیید `SemRequestUriAccess` به پاسخ `501` می‌رسند. برخلاف آزمون مرحلهٔ ۵۸، سیاست با یک claim آزمایشی جایگزین نشده است: کنترلرهای اصلی، handler سیاست، `SemClaimsIdentityResolver`، `TenantMiddleware` و `TenantJwtValidationMiddleware` اجرا می‌شوند. listener واقعی Kestrel فقط روی loopback است. توکن‌های آزمون با کلید موقت در حافظه امضا و با JwtBearer چارچوب اعتبارسنجی می‌شوند؛ داده‌های ACL و تعیین tenant عمداً آزمایشی‌اند. اعتبارسنجی سخت‌گیرانهٔ DI در آزمون روشن است و هیچ ثبت برنامهٔ اصلی تغییر نکرده است.

در Java، `SemSecurityUtilityService.checkAccess` به نقش `Administrators`، پیش‌فرض بودن صفحه یا مجوز نقش روی صفحه متکی است. همین شاخه‌ها در آزمون پوشش دارند. در .NET، نبود یا ناشناخته بودن صفحه به رد دسترسی می‌انجامد؛ آزمون این رفتار را از اجرای Java نتیجه نمی‌گیرد. بررسی ایستای `db.sql` نشان داد `tblPage` و `tblPageAccess` ستون مستقیم tenant ندارند. بنابراین آزمون اختلاف شناسهٔ tenant فقط رفتار middleware را ثابت می‌کند و تعیین tenant از دیتابیس، دامنهٔ واقعی ACL و جداسازی داده‌ها هنوز به اعتبارسنجی مستقل نیاز دارند.

## شواهد و حدودشان

- Build کامل با SDK `10.0.403`: صفر خطا و ۵۶۶ هشدار. Restore آفلاین با `NuGetAudit=false` ممیزی امنیتی نیست. هر ۱۱۴۶ فایل `.cs` و `.csproj` موجود در سورس اصلی بستهٔ مرحلهٔ ۵۸ با نسخهٔ کاری مقایسه شد؛ تفاوتی پیدا نشد.
- میزبان کامل Development با DI سخت‌گیرانه، migration خاموش و رشتهٔ اتصال غیرواقعی روی loopback بالا آمد. probe میزبان کامل هیچ درخواست HTTP یا آزمون دیتابیس انجام نداد.
- آزمون جداگانهٔ HTTP: هر ۲۹ بررسی موفق بود. برای هر هفت مسیر، درخواست ناشناس `401`، نقش بدون مجوز `403` و نقش مجاز `501` با کد دقیق مسیر دریافت کرد. شاخه‌های صفحهٔ پیش‌فرض، مدیر، هدر غایب، صفحهٔ ناشناخته، tenant ناشناخته، عدم تطابق tenant، Bearer نامعتبر و شناسهٔ غایبِ بازکردن قفل نیز تأیید شدند.
- `KeycloakAuthenticationExtensions`، `LocalUserClaimsMiddleware`، ابطال نشست، LDAP، resolver و ACL مبتنی بر SQL Server و rollback در این آزمون اجرا نمی‌شوند. به‌ویژه `401` این آزمون رفتار JwtBearer آزمایشی است؛ handler چالش Keycloak در سورس برای بعضی موارد `403` برمی‌گرداند و قرارداد HTTP تولیدی باید جداگانه بررسی شود.
- هیچ فرمان SQL علیه دیتابیس اجرا نشد، SQL مرحلهٔ ۴۲ اعمال نشد و هیچ مسیر نوشتن جدیدی فعال نشد.

## اجرا از ریشهٔ آرشیو

```bash
dotnet build SemBackDotNet10/SemBackDotNet10.csproj
bash SemBackDotNet10/migration/verify-stage51-host.sh SemBackDotNet10/bin/Debug/net10.0/SemBackDotNet10.dll
dotnet build Stage59PolicyBoundary/PolicyBoundary.csproj
(
  set -e
  dir=$(mktemp -d)
  trap 'rm -rf -- "$dir"' EXIT
  cp -a Stage59PolicyBoundary/bin/Debug/net10.0/. "$dir/"
  cd "$dir"
  env -i PATH="$PATH" HOME="$dir" DOTNET_CLI_HOME="$dir" dotnet ./PolicyBoundary.dll
)
```

لاگ‌های مرحله در `SemBackDotNet10/migration/verification/` قرار دارند. برای مرحلهٔ بعد، ابتدا HTTP میزبان کامل با IdP آزمایشی و نگاشت حساب و نقش واقعی بررسی شود. آزمون SQL/rollback و Stage42 فقط پس از بازبینی DBA و روی دیتابیس صریحاً تعیین‌شده، خالی و یک‌بارمصرف انجام شود. تا آن زمان مسیرهای نوشتنی غیرفعال بمانند.
