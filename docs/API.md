# API Дневник.ру: проверка официальности и карта методов

Дата проверки: **2026-12-02**. Все утверждения ниже либо подтверждены запросом к серверу, либо взяты из официальной спецификации. Если данных в спецификации нет, это указано явно.

Базовый URL: `https://api.dnevnik.ru/v2/`. Сервер входа: `https://login.dnevnik.ru`.

## 1. Официальность API

| Проверка | Результат |
|---|---|
| `GET https://api.dnevnik.ru/` | HTTP 200. Страница «REST API»: описание API, ссылка на Swagger, разделы OAuth2, scope, типы ошибок. |
| `GET https://api.dnevnik.ru/partners/swagger/ui/index` | HTTP 200, `<title>Partners API</title>`. Страница подключает `/swagger/partners_2.0/swagger.json` и `/swagger/partners_1.0/swagger.json`. |
| `GET /swagger/partners_2.0/swagger.json` | HTTP 200, `application/json`. `info.title = "Partners API 2.0"`, `version = 2.0`, 175 путей. |
| `GET /swagger/partners_1.0/swagger.json` | HTTP 200, `application/json`. `info.title = "Partners API 1.0"`, `version = 1.0`, 178 путей. |
| TLS `api.dnevnik.ru:443` | CN=`dnevnik.ru`, SAN `*.dnevnik.ru` и `dnevnik.ru`; издатель `Let's Encrypt YR2`; срок 2026-09-23 — 2026-12-22; TLS 1.2. Отдельного CN `api.dnevnik.ru` нет, хост покрыт wildcard; стандартная проверка сертификата проходит. |
| `GET /v2/users/me` без токена | HTTP 401, `{"type":"tokenRequired","description":"You must supply valid token to access method"}`. |
| `http://api.dnevnik.ru/` | HTTP 301 на HTTPS. |

Вывод: API официальный — домен `dnevnik.ru`, документация и Swagger на нём же, вход через `login.dnevnik.ru`, TLS валиден для хоста.

Особенности спецификации: не заданы `host`/`basePath`; нет `securityDefinitions` — заголовок `Access-Token` объявлен параметром в каждой операции отдельно.

## 2. OAuth2

### 2.1 Авторизация в браузере

`GET https://login.dnevnik.ru/oauth2` — без активной сессии отвечает 302 на `https://login.dnevnik.ru/login/?ReturnUrl=<oauth2-url>` (проверено).

| Параметр | Значение |
|---|---|
| `response_type` | `token` или `code` |
| `client_id` | идентификатор приложения, выданный при регистрации |
| `scope` | права через запятую |
| `redirect_uri` | адрес возврата |
| `state` | опционально, возвращается обратно |

Права доступа из документации: `CommonInfo` (личные данные), `ContactInfo`, `FriendsAndRelatives` (друзья и родственники), `EducationalInfo` (школа и успеваемость), `SocialInfo`, `Files`, `Wall`, `Messages`. Приложению нужны `CommonInfo,FriendsAndRelatives,EducationalInfo`.

Возврат:

- `response_type=token` → `redirect_uri#access_token=<token>&state=<state>` — токен во фрагменте, на сервер не уходит;
- `response_type=code` → `redirect_uri?code=<code>&state=<state>` — код обменивается на токен через API;
- отказ → `error=access_denied`; ошибки запроса → `invalid_request`, `unauthorized_client`, `invalid_scope`.

### 2.2 Обмен кода на токен

`POST https://api.dnevnik.ru/v2/authorizations`, `Content-Type: application/json`, тело — `TokenRequest`:

| Поле | Тип | Смысл |
|---|---|---|
| `code` | string | код из `response_type=code` |
| `client_id` | string (uuid) | идентификатор приложения |
| `client_secret` | string (uuid) | секрет приложения |
| `grant_type` | `NotSet` \| `AuthorizationCode` \| `RefreshToken` | тип запроса |
| `refreshToken` | string | нужен при `grant_type=RefreshToken` |

Ответ — `Authorization`: `accessToken`, `expiresIn` (int64, секунды), `refreshToken`, `scope`, `user` (int64), а также `expiresIn_str`, `user_str`.

Обязательность полей в схеме не размечена. Проверено: запрос без `code` (только `grant_type`) даёт HTTP 400 `{"type":"parameterInvalid","description":"Request code is empty"}`. В API 1.0 тот же метод доступен как `POST /v1/authorizations`.

### 2.3 Передача токена

- Заголовок `Access-Token: <token>` — объявлен обязательным в каждой операции Swagger.
- Параметр `access_token` в query — описан на странице документации; проверено, что маршрут его принимает (неверный токен даёт `invalidToken`, а не `tokenRequired`).

Предпочтителен заголовок: query-параметр попадает в логи и историю.

### 2.4 Срок жизни токена

Фиксированное значение TTL **не описано** ни на странице документации, ни в спецификации. Сервер возвращает `expiresIn` в секундах и `refreshToken`; обновление — тот же `POST /v2/authorizations` с `grant_type=RefreshToken`.

### 2.5 Password grant отсутствует

В `TokenRequest` нет `grant_type=password`; в спецификации 2.0 строка `password` не встречается вовсе (в 1.0 — только поля моделей пользователя, не grant). Публично документированный password-grant отсутствует. Единственный документированный путь — OAuth2 в браузере.

## 3. Вход по логину и паролю через HTML-форму

Официальная страница входа: `GET https://login.dnevnik.ru/login/` (HTTP 200). Форма: `<form class="login" method="POST">` без атрибута `action`, то есть POST на тот же URL с полями `ReturnUrl`, `login`, `password` и служебными (капча, fingerprint).

Фактические поля формы (проверено по HTML 2026-12-02): `ReturnUrl` (hidden), `login`, `password`, `Captcha.Input` + `Captcha.Id` (капча), `FingerprintId` (hidden), `exceededAttempts` (hidden). Значения `ReturnUrl` — OAuth2-URL; после успешного входа браузер возвращается на `redirect_uri` с `access_token` во фрагменте (по документации; без учётных данных не проверялось).

Это **не документированный публичный API**: обычная HTML-форма, её поля, капча и разметка могут меняться без предупреждения. Возможны капча, 2FA и вход через ССО (ЕСИА/Госуслуги) — в этих случаях логин/пароль может не приниматься. В спецификации есть отдельные методы ЕСИА (`/authorizations/esia/v2`), то есть для школ с входом через Госуслуги парольная форма не применяется. Приложение не обходит защиты: официальный и устойчивый путь — OAuth2 в системном браузере.

## 4. Методы API 2.0

Все методы требуют `Access-Token` (кроме отмеченных), формат ответа — JSON.

| Метод | Параметры | Назначение | Ключевые поля ответа |
|---|---|---|---|
| `GET /v2/users/me` | — | профиль пользователя | `id`, `personId`, `login`, `fullName`, `shortName`, `locale`, `timezone`, `roles[]` |
| `GET /v2/users/me/context` | — | контекст: дети, школы, группы | `userId`, `personId`, `roles[]`, `children[].personId`, `schools[].{id,name,type,groupIds}`, `eduGroups[]`, `schoolIds`, `groupIds`. Нужны scope `CommonInfo`, `FriendsAndRelatives`, `EducationalInfo` |
| `GET /v2/users/me/children` | — | id детей (scope `FriendsAndRelatives`) | массив `int64` (`personId`). Вариант `/v2/users/me/childrenrelatives` возвращает объекты `{person, relatives[].type}`, где `type` — `Mother`, `Father`, `Tutor` и др. |
| `GET /v2/persons/{person}/edu-groups` | path `person` | учебные группы ребёнка | `EduGroup[]`: `id`, `schoolID`, `type`, `name`, `fullName`, `status`, `studyyear`, `journaltype`. Альтернативы: `/v2/persons/{person}/schools/{school}/edu-groups`, `/v2/users/me/edu-groups` (только id групп текущего пользователя) |
| `GET /v2/edu-groups/{eduGroup}` | path `eduGroup` | карточка класса | `id`, `schoolID`, `name`, `fullName`, `timetable`, `studyyear`, `journaltype`, `status`, `subjects[]` |
| `GET /v2/edu-groups/{eduGroup}/subjects` | path `eduGroup` | предметы класса в текущем периоде | `Subject[]`: `id`, `name`, `knowledgeArea`, `halfYear` |
| `GET /v2/edu-groups/{eduGroup}/reporting-periods` | path `eduGroup` | отчётные периоды | `ReportingPeriod[]`: `id`, `number`, `type` (`Quarter`/`Semester`/`Trimester`), `name`, `start`, `finish`, `year` |
| `GET /v2/persons/{person}/groups/{group}/schedules` | path `person`, `group`; query `startDate`, `endDate` (date-time, необязательные) | расписание ученика | `days[]`: `date`, `lessons[]` (`id`, `title`, `number`, `subjectId`, `status`, `place`, `building`, `hours`, `works[]`, `teachers[]`), `homeworks[]`, `marks[]`, `subjects[]`, `lessonLogEntries[]`, `teachers[]`, `nextDate` |
| `GET /v2/persons/{person}/school/{school}/homeworks` | path `person`, `school`; query `startDate`, `endDate` | домашние задания за период | `works[]`, `subjects[]`, `lessons[]`, `files[]`, `teachers[]`; `Work`: `text`, `targetDate`, `sentDate`, `type`, `status`, `isImportant`, `maxMarkValue`, `tasks[]`. Есть вариант `/v2/users/me/school/{school}/homeworks` |
| `GET /v2/persons/{person}/edu-groups/{group}/marks/{from}/{to}` | path `person`, `group`, `from`, `to` (date-time) | оценки ребёнка за период | `Mark[]`: `id`, `type`, `value`, `textValue`, `date`, `work`, `lesson`, `mood`, `use_avg_calc` |
| `GET /v2/edu-groups/{group}/marks/{from}/{to}` | path `group`, `from`, `to` | оценки всей группы за период | тот же `Mark[]`, но по всем ученикам — журнал класса. В спецификации нет указания, что метод доступен родителю; для родителя использовать персональный метод |
| `GET /v2/persons/{person}/edu-groups/{group}/final-marks` | path `person`, `group` | итоговые оценки по предметам | `SubjectFinalMark[]`: `subject`, `final-mark` (`Mark`) |
| `GET /v2/persons/{person}/reporting-periods/{period}/avg-mark` | path `person`, `period` | средняя/средневзвешенная за период | `string` (число строкой). По предмету — `/v2/persons/{person}/reporting-periods/{period}/subjects/{subject}/avg-mark` |
| `GET /v2/persons/{person}/lesson-log-entries` | path `person`; query `startDate`, `endDate` | посещаемость за период | `logEntries[]` (`person`, `lesson`, `status`, `comment`, `createdDate`), `lessons[]` |
| `GET /v2/edu-groups/{eduGroup}/timetables` | path `eduGroup` | звонки | `Timetable`: `Name`, `Start`, `FirstLessonNumber`, `Items[]`; `TimetableItem`: `Id`, `Start`, `Finish`, `Name`, `Type`, `DaysOfWeek[]`, `LessonNumber`. Имена полей — с заглавной буквы. Альтернатива по школе: `GET /v2/schools/{school}/timetables` (`Timetable[]`) |
| `GET /v2/works/{work}` | path `work` | детали работы/ДЗ | `Work`: `text`, `type`, `status`, `targetDate`, `sentDate`, `tasks[]`, `files[]`, `maxMarkValue` |

Методы, объявленные в спецификации без `Access-Token`: `GET /v2/marks/values` (системы оценок и допустимые значения), `GET /v2/lesson-log-entries/statuses` (статусы посещаемости).

## 5. Форматы и семантика

### 5.1 Даты

- Формат — ISO 8601, `format: date-time`; пример из спецификации: `"2008-09-01T00:00:00"` (смещение не указано).
- `startDate`/`endDate` — query-параметры; `from`/`to` в `marks` — сегменты пути, требуют URL-кодирования (`:`).
- Для звонков `Start`/`Finish` описаны как местное время; `nextDate` — дата следующего учебного дня. Смещение/часовой пояс сервер явно не сообщает — время следует трактовать как локальное время школы.

### 5.2 Идентификаторы

- Все id — `integer`/`int64`; в JSON это числа. В .NET использовать `long`, не `int`.
- Дублирующие строковые поля `*_str` (`id_str`, `personId_str`, `schoolId_str`, `subject_str`, `work_str`, `lesson_str` и т.п.) повторяют значение числом в виде строки. Есть не у всех сущностей (например, у `TimetableItem` только `Id`).
- `Mark.person`/`lesson`/`work` — int64-ссылки на другие сущности; отдельного объекта в ответе нет.

### 5.3 Оценки

- `Mark.type` — система оценивания (`mark5` и др.; полный перечень — `GET /v2/marks/values`, ответ «система → массив значений»). Enum в спецификации для `Mark.type` не задан.
- `Mark.value` — значение в системе, `Mark.textValue` — текст в локализации пользователя.
- `Mark.mood`: `NotSet`, `Good`, `Average`, `Bad`.
- `Mark.use_avg_calc` (bool) — учитывать ли оценку в средней; `Mark.number` — порядковый номер при двойной оценке.

### 5.4 Статусы

- `Lesson.status`: `NotInitialised`, `Initialised`, `Started`, `Cancelled` (отменённый урок — `Cancelled`).
- `LessonLogEntry.status`: справочник `GET /v2/lesson-log-entries/statuses`, пример — `Attend`, `Absent`, `Ill`, `Late`, `Pass`. Enum в схеме не задан.
- `Work.status` и `Task.status` — строки без enum, в описании пример `Sent`.
- Роли: значения (`EduParent`, `EduStudent`, `EduStaff` и др.) перечислены в enum схемы `GET /v2/users/me/roles`; в `context.roles` enum не задан.

### 5.5 Ошибки

Тело ошибки: `{"type": "...", "description": "..."}`. Перечень типов из документации: `InvalidRequest`, `ParameterInvalid`, `ApiResourceUnavailable`, `ApiMethodNotSupported`, `ApiRequestLimit`, `ApiServerError`, `ApiHttpsRequired`, `AuthorizationInvalidToken`, `AuthorizationTokenRequired`, `AuthorizationOutOfScope`, `AuthorizationNotOwner`, `AuthorizationOwnerForbidden`, `AuthorizationSystemForbidden`.

На практике API 2.0 возвращает `type` в camelCase — проверено:

| HTTP | `type` | Когда |
|---|---|---|
| 401 | `tokenRequired` | токен не передан |
| 401 | `invalidToken` | токен недействителен или просрочен |
| 400 | `parameterInvalid` | неверный параметр (например, пустой `code` в `POST /v2/authorizations`) |

HTTP-код для `ApiRequestLimit` не описан в спецификации. В ответах присутствует заголовок `X-Correlation-Id` (не документирован) — полезен для обращения в поддержку, токен в него не попадает.

## 6. Ограничения и риски

- **Ответы могут меняться.** API расширяет объекты; неизвестные поля нужно игнорировать, не завязываться на порядок и полный набор полей. В реальных ответах встречаются `null` в необязательных числовых и списочных полях (`eduGroups[].timetable`, `eduGroups[].subjects`, `works[].maxMarkValue`); клиент обрабатывает их как `null`/пустой список/0, а не падает.
- **Родителю нужен `FriendsAndRelatives`.** Без этого scope список детей пуст или приходит `AuthorizationOutOfScope`; `EducationalInfo` без `FriendsAndRelatives` не даёт данных ребёнка.
- **Password-grant нет.** Логин/пароль можно провести только через HTML-форму (раздел 3) — это не API и не гарантия стабильности.
- **Капча/2FA/ССО.** Форма может потребовать капчу (`Captcha.Input`/`Captcha.Id`), код 2FA или вход через ЕСИА; в этих сценариях автоматический вход логином/паролем невозможен. Приложение не обходит защиты.
- **`client_id`.** Должен быть выдан при регистрации приложения; использование `client_id` сторонних клиентов документацией не описано и не гарантируется. Приложение по умолчанию использует публичный `client_id` из открытых примеров (`b8006d75-70a9-4291-885c-13d8511bb2ae`) как резервный вариант; для устойчивой работы зарегистрируйте своё приложение и задайте `DNEVNIK_CLIENT_ID`. Публичный `client_id` не является секретом.
- **Токен — секрет.** Не логировать, не писать в URL, не отправлять в трекеры; хранить в защищённом хранилище (DPAPI), в тексте ошибок и логах оставлять только `X-Correlation-Id`.
- **Оценки группы.** `GET /v2/edu-groups/{group}/marks/...` отдаёт данные всего класса — для родителя использовать персональный метод.
- **Даты и часовые пояса.** Смещение не сообщается, время локальное для школы; конвертацию делать явно.
- **Лимиты.** Конкретные значения `ApiRequestLimit` не описаны; нужны backoff и кэш справочников.
- **Только HTTPS.** HTTP редиректится 301; API требует HTTPS.

## 7. Источники

Проверено 2026-12-02:

- https://api.dnevnik.ru/ — общая документация, OAuth2, scope, ошибки
- https://api.dnevnik.ru/partners/swagger/ui/index — Swagger UI
- https://api.dnevnik.ru/swagger/partners_2.0/swagger.json — Partners API 2.0
- https://api.dnevnik.ru/swagger/partners_1.0/swagger.json — Partners API 1.0
- https://login.dnevnik.ru/oauth2 — OAuth2-авторизация
- https://login.dnevnik.ru/login/ — HTML-форма входа
