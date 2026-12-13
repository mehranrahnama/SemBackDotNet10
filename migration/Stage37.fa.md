# مرحلهٔ ۳۷ — خواندن جزئیات و دانلود تکی پیوست‌ها

## تغییرات

- `Common/controller/StoredAttachmentDetailController.cs`: دو مسیر موجود `GET /api/v1/files/detail/entity/{entityName}/{entityId}` و `GET /api/v1/files/download/file/{attachmentId}` به کنترلی منتقل شدند که به `IStoredAttachmentControllerService` نیاز ندارد. DTO قبلی و سیاست `SemRequestUriAccess` حفظ شده‌اند. `downloadUrl` به‌صورت مسیر نسبی به مبدأ، با `PathBase` برنامه ساخته می‌شود؛ Java برای همین فیلد URL مطلق می‌سازد. سازگاری این تفاوت با کلاینت مستقر باید بررسی شود.
- `Common/controller/AttachmentPageController.cs`: بررسی مالک پیوست با مستأجر و سطح برنامه‌ریزی انجام می‌شود. شناسهٔ `MEASURE` از جدول شاخص و کاتالوگ حل می‌شود؛ شناسهٔ `ACTION_PLAN_ACTIVITY` از `entityId` فعالیت حل می‌شود و کلید تکراری بین فعالیت‌ها پذیرفته نمی‌شود. پیوست متعلق به مستأجر دیگر یا بدون مالک معتبر، به‌صورت `404` و نبود مجوز برای سطحِ مالک در مستأجر جاری به‌صورت `403` پاسخ داده می‌شود.
- دانلود تکی پیش از دریافت محتوای فایل، مالکیت را بررسی می‌کند. سقف ۳۲ MiB بر اساس طول واقعی داده، نه `file_size`، اعمال می‌شود (`413`). نبود فایل `404` است. مسیرهای بارگذاری، ویرایش، حذف و دانلود گروهی تغییری نکرده‌اند و DI آن‌ها همچنان باز است.

## نتیجهٔ آزمون مستقل

Build پروژهٔ آزمون با صفر خطا و هشدار انجام شد. آزمون SQLite و HTTP موفق شدند: پاسخ جزئیات، لینک دانلود با `/sem`، محتوای فایل و هدرهای دانلود، رد دسترسی بین مستأجرها و مالک مبهم فعالیت، و پاسخ‌های `401`، `403`، `404` و `413` بررسی شدند.

`Stage37Smoke/Smoke.csproj` کنار پوشهٔ اصلی در ZIP قرار دارد. آزمون فایل‌های واقعی کنترلر و بررسی مالک را کامپایل می‌کند ولی از SQLite درون‌حافظه و جایگزین‌های آزمایشی برای وابستگی‌ها استفاده می‌کند. آزمون HTTP در میزبان جداگانهٔ ASP.NET Core با سیاست آزمایشی اجرا می‌شود؛ پردازش JWT، مجوزهای واقعی برنامه، `SemDbContext` اصلی و رفتار SQL Server جزو پوشش آن نیستند.

```bash
dotnet run --project Stage37Smoke/Smoke.csproj
```

## موارد باز

- Restore اصلی در دسترسی آنلاین به NuGet با EOF، `HTTP 429` و اتمام مهلت مواجه شد. از جمله بسته‌های `MiNET`، `Microsoft.Data.SqlClient`، `Elastic.Clients.Elasticsearch` و `DocumentFormat.OpenXml` کامل دریافت نشدند. Build کامل انجام نشد؛ نسخه‌ها تغییر نکردند.
- هنوز اجرای endpointهای اصلی روی SQL Server (به‌ویژه Stakeholder، PESTEL و Porter) و بررسی JSON واقعی `measureCatalog` لازم است. DI عمومی `IUserService`، عملیات باقیماندهٔ `IStoredAttachmentControllerService` و مسیرهای نوشتن مقدار روزانه و انحراف باز هستند.
- تعریف `dbo.tblCriteria` و `dbo.tblActionCriteria` که کنترلرهای فعلی می‌خوانند، در `db.sql` ارائه‌شده پیدا نشد. `dbo.tblActionCriteriaActPlan` در این فایل تعریف شده، اما معادل بودن آن تأیید نشده؛ نام جدول‌ها بدون قرارداد معتبر تغییر نکرد.
- سورس `ImportanceExpectationsMatrix` پیدا نشد. اصلاح خطای React به خود کامپوننت و پاسخ واقعی `getAllWithPriority` نیاز دارد. خطاهای گزارش‌شدهٔ LDAP و `StrategyMapData` هم در محیط مستقر دوباره آزموده نشده‌اند.
