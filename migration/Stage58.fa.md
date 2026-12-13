# مرحلهٔ ۵۸ — راه‌اندازی سخت‌گیرانهٔ میزبان بدون گردش‌کار ناقص کاربر و نقش

## تغییر

- در `Program.cs` ثبت‌های `UserServiceImpl` و `IUserRoleService → UserRoleServiceImpl` حذف شدند؛ سورس و قراردادها حذف یا با پیاده‌سازی صوری جایگزین نشدند. در ثبت‌های فعال و سازنده‌های کنترلرها، مصرف‌کننده‌ای برای سرویس قدیمی نقش پیدا نشد؛ خواندن نقش از مسیرهای باریک موجود، از جمله `IUserRoleReader` و `IUserRoleRepository`، دست‌نخورده ماند. همهٔ تنظیمات اعتبارسنجی DI حفظ شدند.
- در `basicDomain/controller/UserController.cs` مسیریابی و `[CheckAccess]` حفظ شد. ویرایش، ساخت، حذف و بازکردن قفل کاربر، همگام‌سازی Active Directory و شمارش کاربران فعال پس از عبور از کنترل دسترسی و اعتبارسنجی ورودی، `501` با بدنهٔ `{"error":"USER_WORKFLOW_DISABLED"}` می‌دهند. نبود شناسه در درخواست بازکردن قفل همچنان `400` است. پرس‌وجوهای مستقل صفحه‌بندی، جزئیات، مدیر و تسهیلگر تغییر نکردند. پاسخ `501` هم‌ارزی با Java نیست؛ نمایش صریحِ پیاده‌سازی‌نشدن گردش‌کار است.

## یافته‌های Java و SQL

در Java، `UserRoleServiceImpl.createOrDelete` برای فهرست ورودیِ غیرخالی `deactivateUser` را صدا می‌زند. عملیات Java توکن‌های refresh حساب‌های کاربر را وارد blacklist می‌کند، توکن‌های حساب را حذف می‌کند و توکن‌های منقضی‌شده را پاک می‌کند؛ پرچم `LoginDisabled` را تغییر نمی‌دهد. پیش از اتصال دوباره باید مجوز تغییر نقش، جداسازی tenant و اتمی‌بودن تغییر نقش و ابطال نشست روی SQL Server اثبات شوند. ثبت‌نکردن سرویس قدیمی این رفتار را پیاده‌سازی نمی‌کند.

Java شمارش کاربران فعال را به `dbo.CountActiveUsers` واگذار می‌کند. این رویه در `db.sql` پارامتر tenant ندارد. نسخهٔ `dbo.CountActiveUsersByPlanIdLevelId` هم `LevelId` را فقط در شاخهٔ فعالیت اعمال می‌کند، نه در شاخهٔ Measure. اجرای مستقیم رویه‌ها یا استفاده از نسخهٔ سطح‌دار به‌عنوان جایگزین امن، بدون تأیید مالکیت دوره و طرح آزمون چندمستأجری انجام نشد.

## شواهد

- Restore کامل با فید آفلاین و `NuGetAudit=false` موفق شد؛ این ممیزی امنیتی نیست. Build کامل SDK `10.0.403`: صفر خطا و ۵۶۶ هشدار.
- `migration/verify-stage51-host.sh` با `DependencyInjection__DeferValidationInDevelopment=false`، migration خاموش و رشتهٔ اتصال غیرواقعی، میزبان Development را روی loopback بالا آورد. probe موفق بود؛ هیچ درخواست HTTP به میزبان کامل و هیچ آزمون دیتابیس در این probe انجام نشد.
- آزمون HTTP ایزوله با کنترلر واقعی و سیاست و هویت آزمایشی: ۱۸ بررسی برای شش مسیر (`401` ناشناس، `403` فاقد مجوز و `501` مجاز همراه با کد موردانتظار)، یک بررسی `400` برای شناسهٔ ناموجود در بدنه، و دو بررسی `200` که فقط واگذاری مسیرهای مدیر/تسهیلگر به Directory آزمایشی را ثابت می‌کنند. آزمون Query واقعی کاربران، JWT/LDAP، تصمیم‌گیری ACL، tenant و rollback انجام نمی‌دهد.
- مقایسه با بستهٔ مرحلهٔ ۵۷ فقط تفاوت `Program.cs` و `basicDomain/controller/UserController.cs` را در فایل‌های قبلی تأیید کرد. هیچ SQL اجرا نشد، Stage42 اعمال نشد و مسیر نوشتن جدیدی فعال نشد.

## اجرا از ریشهٔ آرشیو

```bash
dotnet build SemBackDotNet10/SemBackDotNet10.csproj
bash SemBackDotNet10/migration/verify-stage51-host.sh SemBackDotNet10/bin/Debug/net10.0/SemBackDotNet10.dll
dotnet build Stage58UserBoundary/UserBoundary.csproj
dir=$(mktemp -d)
cp -a Stage58UserBoundary/bin/Debug/net10.0/. "$dir/"
dotnet "$dir/UserBoundary.dll"
rm -rf "$dir"
```

اجرای آزمون از مسیر موقت، مشکل بارگذاری DLL در مسیر کاری `/mnt/data` را در این محیط دور زد. لاگ‌های نهایی در `SemBackDotNet10/migration/verification/` قرار دارند.

## قدم بعدی

اکنون که میزبان با اعتبارسنجی سخت‌گیرانه شروع می‌شود، آزمون HTTP با پیکربندی واقعی مجوز و تست دیتابیس را جداگانه انجام دهید. آزمون پذیرش SQL فقط پس از بازبینی DBA و روی پایگاه خالی، یک‌بارمصرف و صریحاً تعیین‌شده انجام شود. تغییر نقش/ابطال نشست، شمارش کاربران و گردش‌کارهای نوشتنی تا اعتبارسنجی رفتار Java، مجوزها، جداسازی tenant و rollback به میزبان متصل نشوند.
