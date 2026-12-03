# מדיניות פרטיות – S.Y PC OPTIMIZER AI
# Privacy Policy – S.Y PC OPTIMIZER AI

**S.Y Phone Truck – פתרונות טכנולוגיים חכמים** · https://phonetruck.co.il · 052-546-6304
Applies to version 1.0.

## עברית

1. **עיבוד מקומי.** כל הסריקות, הניתוח, ציון הבריאות, ההמלצות של "הטכנאי המקומי" והדוחות נעשים במחשב עצמו. אין שרת של S.Y Phone Truck שמקבל נתונים, ואין טלמטריה, אנליטיקה או פרסומות.
2. **מה נשמר במחשב:** היסטוריית סריקות (ממצאים, מדדים ופרטי מחשב בסיסיים), יומן פעולות לשחזור, התראות, הגדרות ויומני תקלות (`Logs`, נשמרים 14 יום).
   - **מיקום:** במתקין – `%LOCALAPPDATA%\SYOptimizer`. בגרסה הניידת – `SYOptimizerData` ליד הקובץ.
   - **מחיקה:** מחיקת התיקייה מוחקת את כל הנתונים. הסרת התוכנה משאירה את הנתונים, כדי לא למחוק היסטוריה בלי כוונה.
3. **פרטי לקוח** (שם, טלפון, מספר קריאה, שם טכנאי) נשמרים רק אם הוזנו. הם משמשים רק בדוחות ולא נשלחים לשום מקום.
4. **בדיקות רשת:** בבדיקת הרשת התוכנה פונה ליעדים הבאים, בלי לשלוח מידע אישי:
   - Ping לשער ברירת המחדל (הנתב), ל-`1.1.1.1` (Cloudflare) ול-`8.8.8.8` (Google).
   - שאילתת DNS ובקשת HTTP ל-`www.msftconnecttest.com` (אותה בדיקה ש-Windows עצמה מבצעת).
5. **AI בענן – רק בהסכמה:** כברירת מחדל לא נשלח שום דבר. אם בחרת ספק (Anthropic Claude / OpenAI), הזנת מפתח וסימנת הסכמה:
   - **מה נשלח:** סיכום טקסט של הסריקה – מדדים, ממצאים ונתונים שלא נאספו – והשאלה שלך.
   - **מה מוסר לפני השליחה:** שם המחשב, שם המשתמש, שם הלקוח והטלפון, הטכנאי, כתובות דוא"ל, IP ו-MAC, SID, GUID, נתיבי משתמש ושמות קבצים אישיים.
   - **תצוגה מקדימה:** כשהיא מופעלת (ברירת מחדל), מוצג הטקסט המדויק, ושום דבר לא נשלח בלי לחיצה על "שלח".
   - **אחרי השליחה:** הנתונים כפופים למדיניות של הספק שבחרת.
   - **מודל מקומי (Ollama):** הנתונים לא יוצאים מהמחשב או מהרשת המקומית.
6. **מפתחות API** נשמרים מוצפנים ב-Windows DPAPI, קשורים למשתמש הנוכחי. הם לא מוצגים שוב ולא נכתבים ליומנים או לדוחות.
7. **תוכן קבצים ויומנים** מטופל כנתונים בלבד ואף פעם לא כהוראות לביצוע. ה-AI לא יכול להריץ פקודות.
8. **מה התוכנה לא קוראת:** סיסמאות, עוגיות ותוכן קבצים אישיים. למציאת כפילויות מחושב Hash של קבצים, ולא נשמר תוכן.

## English (summary)
- **Local processing.** All scanning, scoring, local advice and reports run on the PC. There is no S.Y server, no telemetry, no analytics and no ads.
- **Stored locally:** scan history, the action journal, notifications, settings and logs (logs are kept for 14 days).
  - **Location:** `%LOCALAPPDATA%\SYOptimizer` when installed; `SYOptimizerData` next to the EXE in the portable edition.
  - **Uninstall** keeps this data. Delete the folder to remove it.
- **Network check endpoints:**
  - ICMP ping to the default gateway, `1.1.1.1` and `8.8.8.8`.
  - DNS and HTTP to `www.msftconnecttest.com`.
  - No personal data is sent.
- **Cloud AI is optional and off by default.** It requires a provider, an API key and explicit consent, and a preview is shown before sending by default.
  - **Sent:** a redacted text summary of the scan, plus your question.
  - **Removed before sending:** identifiers such as computer and user names, customer details, e-mail, IP and MAC addresses, SIDs, GUIDs, user paths and personal file names.
  - **Ollama** keeps data on the local machine or LAN.
- **API keys** are encrypted with DPAPI (CurrentUser).
- **AI cannot execute commands.** File and log contents are always treated as untrusted data, never as instructions.
