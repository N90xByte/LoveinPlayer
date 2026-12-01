# فرمت فایل `.enc` نسخه ۲ (`LV24ENC1`)

| آفست | اندازه | توضیح |
|---|---|---|
| 0 | 8 | `LV24ENC1` |
| 8 | 4 | headerLen (کل هدر با MAC) |
| 12 | 4 | chunkSize (پیش‌فرض 1 MiB) |
| 16 | 8 | plainLen (حجم فایل اصلی) |
| 24 | 16 | salt تصادفی (برای هر فایل) |
| 40 | متغیر | `uint16 طول + UTF-8`: نام فایل اصلی، شناسه محصول، تاریخ ساخت |
| انتهای هدر | 32 | HMAC-SHA256(macKey، همه‌ی بایت‌های هدر قبل از MAC) |

بعد از هدر، chunkها پشت هم: `iv(16) | AES-256-CBC/PKCS7 | tag(32)` که `tag = HMAC-SHA256(macKey, u64le(index) | iv | ciphertext)`.
همه‌ی chunkها (به‌جز آخری) اندازه‌ی ذخیره‌ی یکسان دارند ⇒ دسترسی تصادفی (Seek) بدون جدول.

کلیدها: `PRK = HMAC(salt, UTF8(masterKey))` ، `encKey = HMAC(PRK,"LV24-ENC"|0x01)` ، `macKey = HMAC(PRK,"LV24-MAC"|0x01)`.
پیاده‌سازی مرجع مستقل: `tests/lavin_enc.py`.
