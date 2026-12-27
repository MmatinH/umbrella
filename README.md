# umbrella: چتر / Chatr

دستیاری که کار را به فارسی یا انگلیسی می‌گیرد و روی رایانه، جلوی چشم کاربر، انجامش می‌دهد. الگوها: OpenAI Skydive و Claude Duet.

| پوشه | چیست |
|---|---|
| [`windows/`](windows/README.md) | برنامهٔ ویندوز (C#/WPF، ‎.NET Framework 4.8). با Claude Code رسمی و اشتراک Claude خود کاربر کار می‌کند. |
| `web/` | دموی وب؛ `index.html` را در مرورگر باز کن. |
| [`docs/CHATR-REPORT.md`](docs/CHATR-REPORT.md) | گزارش کامل: Skydive، Claude Duet، مسیر ساخت و مشخصات بازسازی از صفر. |
| [`PROMPT.md`](PROMPT.md) | شرح مرتب‌شدهٔ خواستهٔ محصول. |

## ساختن و آزمودن
```
cd windows && dotnet build -c Release        # خروجی: bin/Release/net48/Chatr.exe
cd windows/tests && dotnet build -c Release  # سپس روی ویندوز: bin\Release\net48\Tests.exe
node web/engine.test.js
```

نسخهٔ ویندوز هنوز روی ویندوز واقعی آزموده نشده و برای استفادهٔ شخصی است؛ محدودیت‌ها و حریم خصوصی در [راهنمای آن](windows/README.md) آمده است.
