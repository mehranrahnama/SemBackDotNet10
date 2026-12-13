# مرحلهٔ ۷۵ — بررسی آفلاین SQL خواندن اولویت نیاز ذی‌نفعان

مبنای تحویل: `SemBackDotNet10-Stage74.zip`. هیچ فایل اجرایی برنامه، نگاشت EF برنامه، ثبت DI یا مسیر نوشتن در این مرحله عوض نشد. تغییرات شامل fixture مستقل، گزارش، شاخص پیگیری و لاگ‌های بازتولید است. دستورهای بازتولید در `Stage75NeedPrioritySql/README.md` آمده‌اند.

## چه چیزی آزموده شد؟

fixture متد واقعی `StakeHolderNeedsPriorityRepository.FindDetailByIdAsync` و تنظیمات واقعی `AnalysisModelConfiguration` را با provider `Microsoft.EntityFrameworkCore.SqlServer` نسخهٔ `10.0.14` کامپایل و فراخوانی کرد. `DbContext` کوچک fixture جایگزین کل مدل و میزبان نیست. interceptor بازشدن اتصال را سرکوب کرد و فرمان را پیش از اجرا متوقف کرد. `db.sql` فقط به‌عنوان متن خوانده شد؛ نه وارد دیتابیس شد، نه اجرا شد. تعارض `NU1605` در کش محلی با نسخه‌های صریح IdentityModel فقط در پروژهٔ fixture برطرف شد؛ وابستگی برنامه تغییر نکرد.

## شواهد

ساخت fixture بدون خطا و هشدار انجام شد؛ ۷/۷ بررسی گذشت. فرمان ثبت‌شده `SELECT TOP(2)` با یک `LEFT JOIN` و شش فیلد خروجی است، فیلدهای ممیزی را نمی‌خواند و شناسهٔ ورودی را با پارامتر `Int32` می‌فرستد. شناسهٔ بالاتر از بازهٔ `int` به هیچ فرمانی نمی‌رسد. وجود ستون‌های projection و join در dump بدون حساسیت به حروف تأیید شد. برای `int`، `tinyint` و `float` به‌ترتیب `GetInt32`، `GetByte` و `GetDouble` از metadata استخراج شد؛ این مشاهده اجرای reader یا تبدیل اعشار `Impact` با دادهٔ واقعی را اثبات نمی‌کند.

## تفاوت‌های باز با `db.sql`

- نام `[tblstakeholderneedspriority]` و پنج ستون استفاده‌شده از آن در SQL تولیدی با حروف کوچک‌اند، درحالی‌که DDL از `[tblStakeHolderNeedsPriority]` و نام‌هایی مانند `[StakeHolderNeedsPriorityId]` استفاده می‌کند. روی پایگاه case-sensitive ممکن است فرمان resolve نشود؛ collation محیط مقصد بررسی نشده است.
- `NeedTitle` در dump از نوع `nvarchar(500)` و `StakeHolderTitle` از نوع `nvarchar(200)` است؛ EF هر دو را `nvarchar(max)` می‌بیند و برای هر دو `GetString` انتخاب می‌کند. SELECT ثبت‌شده برای این دو فیلد CAST یا پارامتر متنی ندارد. اختلاف، به‌تنهایی شکست خواندن را اثبات نمی‌کند و اثر بر نوشتن یا migration در این مرحله آزموده نشده است.

## شرط ادامه

پس از تأیید DBA، روی SQL Server آزمایشی و با حساب فقط‌خواندنی، collation و نام واقعی اشیا را بررسی و `migration/sql/verify-stage72-need-priority-readonly.sql` را با نام دیتابیس و شناسه‌های fixture تأییدشده اجرا کنید. سپس GET را در میزبان کامل با مجوز و مستأجر واقعی بازآزمایی کنید. Build کامل میزبان، اجرای SQL، materialization، LDAP/Keycloak، React و PUT/DELETE در این مرحله تأیید نشده‌اند. SQL مرحلهٔ ۴۲ اجرا نشده و مسیرهای نوشتن تأییدنشده همچنان غیرفعال‌اند.
