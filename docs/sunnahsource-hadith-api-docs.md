# Hadith (18 Collections) — API documentation

Sunnah Source Islamic APIs
https://sunnahsource.org/islamicapis/

Look up a single hadith by number, browse a collection, or list all 18 collections. English and Urdu are supported.

## Base URL & authentication

Base URL: `https://sunnahsource.org/islamicapis/api/v1/hadith.php`

Every request must include your API key. Use a request header (recommended):

```
X-API-Key: YOUR_API_KEY
```

Fallback: append `?api_key=YOUR_API_KEY` to the URL. A Bearer token (`Authorization: Bearer YOUR_API_KEY`) is also accepted.

Only `GET` is supported. Rate limit: 60 requests per minute and 2000 per day, per key and per IP.

## Available parameters

| Parameter | Required / optional | Example | Description |
| --- | --- | --- | --- |
| `lang` | Optional | `en` | Language. `en` (default) or `ur`. |
| `book` | Optional | `bukhari` | Collection slug. Omit this to list all 18 collections. |
| `number` | Optional | `1` | Exact hadith number. Aliases: `hadith`, `hadith_number`. |
| `page` | Optional | `1` | Page number when browsing a collection (default 1). |
| `limit` | Optional | `10` | Results per page. Default 10, maximum 50. |
| `q` | Optional | `intention` | Text search (max 100 characters). Alias: `search`. |

## Available languages

- English (`en`)
- Urdu (`ur`)

## Collections (use the slug in `book`)

- Sahih al-Bukhari (`bukhari`)
- Sahih Muslim (`muslim`)
- Sunan Abi Dawud (`abudawud`)
- Jami' at-Tirmidhi (`tirmidhi`)
- Sunan an-Nasa'i (`nasai`)
- Sunan Ibn Majah (`ibnmajah`)
- Muwatta Malik (`malik`)
- Musnad Ahmad (`ahmad`)
- Al-Adab Al-Mufrad (`adab`)
- Bulugh al-Maram (`bulugh`)
- Hisn al-Muslim (`hisn`)
- Mishkat al-Masabih (`mishkat`)
- 40 Hadith Nawawi (`nawawi40`)
- 40 Hadith Qudsi (`qudsi40`)
- Riyad as-Salihin (`riyadussalihin`)
- Shah Waliullah 40 Hadith (`shahwaliullah40`)
- Shama'il Muhammadiyah (`shamail`)
- Special Virtues of the Qur'an's Chapters and Verses (`virtues`)

## Quick code examples

Example request: `https://sunnahsource.org/islamicapis/api/v1/hadith.php?lang=en&book=bukhari&number=1`

### cURL

```bash
curl -sS -H "X-API-Key: YOUR_API_KEY" "https://sunnahsource.org/islamicapis/api/v1/hadith.php?lang=en&book=bukhari&number=1"
```

### JavaScript (fetch)

```js
fetch('https://sunnahsource.org/islamicapis/api/v1/hadith.php?lang=en&book=bukhari&number=1', {
  headers: { 'X-API-Key': 'YOUR_API_KEY' }
})
  .then(r => r.json())
  .then(console.log);
```

### Python (requests)

```python
import requests

r = requests.get(
    "https://sunnahsource.org/islamicapis/api/v1/hadith.php?lang=en&book=bukhari&number=1",
    headers={"X-API-Key": "YOUR_API_KEY"},
    timeout=30,
)
print(r.json())
```

## Response fields

| Field | Description |
| --- | --- |
| `success` | Boolean. `true` on a successful response. |
| `section` | The API section you called (for example `hadith` or `tafseer`). |
| `lang` | Language code used for this response. |
| `data` | The result payload. Shape depends on the section and parameters. |
| `meta` | Optional extra metadata (may be an empty object). |
| `error` | Present only when `success` is `false`. A short error message. |
| `code` | Present only on errors. Machine-readable code such as `unauthorized`. |
| `data.book / data.book_title` | Collection slug and display name (when `book` is set). |
| `data.total / data.page / data.limit` | Result count and pagination. |
| `data.hadiths[]` | Matches. Fields include `hadith_number`, `arabic`, `english` or Urdu text, `narrator`, `grading`, `sunnah_ref`. |
| `data.books[]` | Returned when `book` is omitted — one entry per collection with counts. |

### Sample response

```json
{
    "success": true,
    "section": "hadith",
    "lang": "en",
    "data": {
        "book": "bukhari",
        "book_title": "Sahih al-Bukhari",
        "lang": "en",
        "page": 1,
        "limit": 10,
        "total": 1,
        "hadiths": [
            {
                "book": "bukhari",
                "hadith_number": "1",
                "arabic": "…",
                "english": "…",
                "narrator": "…",
                "sunnah_ref": "Sahih al-Bukhari 1"
            }
        ]
    }
}
```

## Error codes

| Code | Meaning |
| --- | --- |
| `200 OK` | Request succeeded. JSON body has `success: true` and a `data` object. |
| `400 Bad Request` | A parameter is missing or invalid (`code: bad_request`). |
| `401 Unauthorized` | API key missing, invalid, or disabled (`code: unauthorized`). |
| `404 Not Found` | Unknown API section (`code: not_found`). |
| `429 Rate Limited` | More than 60 requests/minute or 2000 /day per key and per IP (`code: rate_limited`). |
| `500 Server Error` | The dataset could not be loaded (`code: server_error`). |

## Notes

- For a single known hadith, pass `book` and `number` together (for example Bukhari 1).

—
Replace `YOUR_API_KEY` with the key from your Sunnah Source dashboard if this file uses the placeholder.
