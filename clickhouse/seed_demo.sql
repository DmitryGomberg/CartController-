-- seed_demo.sql
-- Генерирует правдоподобные события за последние 90 дней в таблицу plk_control.plk_cart_events.
-- Рабочие смены, пик днём, потише ночью, выходные тише, изредка ошибки,
-- на каждое подключение есть отключение, Zone и Reverse между ними.
-- Не подключайте этот файл автоматически в init.sql.
-- Запуск: docker compose exec clickhouse clickhouse-client --multiquery < clickhouse/seed_demo.sql

INSERT INTO plk_control.plk_cart_events
(EventDate, EventDateTime, CartId, LineId, Mode, EventType, Zone, ReverseState, WeightKg, Overload, ErrorMessage, Host, UserOrLineId)
WITH
    -- Опорная точка: 90 дней назад от текущего момента
    ref AS (
        SELECT now() AS now_ts, (now() - toIntervalDay(90)) AS start_ts
    ),
    -- Сессии управления: 250 сессий за 90 дней
    sessions AS (
        SELECT
            number AS session_id,
            start_ts + toIntervalSecond(intDiv(rand() % (90 * 24 * 3600), 1)) AS start_time,
            rand() % 2 AS mode_flag   -- 0 = Hand, 1 = Auto
        FROM numbers(250) AS n
        CROSS JOIN ref
        WHERE start_ts + toIntervalSecond(intDiv(rand() % (90 * 24 * 3600), 1)) >= start_ts
    ),
    -- Сдвиг сессий к рабочим часам (8:00–20:00) с вероятностью 70%
    weighted_sessions AS (
        SELECT
            session_id,
            CASE
                WHEN rand() % 10 < 7 THEN
                    -- Рабочие часы: 8:00–20:00 того же дня
                    toStartOfDay(start_time) + toIntervalHour(8 + rand() % 12) + toIntervalSecond(rand() % 3600)
                ELSE start_time
            END AS start_time,
            mode_flag
        FROM sessions
    ),
    -- Выходные (Сб, Вс) — сессий в 3 раза меньше
    weekend_filtered AS (
        SELECT * FROM weighted_sessions
        WHERE toDayOfWeek(start_time) < 6 OR rand() % 3 = 0
    ),
    connect_events AS (
        SELECT
            session_id,
            start_time AS EventDateTime,
            mode_flag
        FROM weekend_filtered
    ),
    disconnect_events AS (
        SELECT
            session_id,
            start_time + toIntervalHour(1 + rand() % 5) AS EventDateTime,
            mode_flag
        FROM weekend_filtered
    ),
    zone_events AS (
        SELECT session_id, start_time + toIntervalMinute(rand() % 55) AS EventDateTime, mode_flag FROM weekend_filtered
        UNION ALL
        SELECT session_id, start_time + toIntervalMinute(rand() % 55) AS EventDateTime, mode_flag FROM weekend_filtered
        UNION ALL
        SELECT session_id, start_time + toIntervalMinute(rand() % 55) AS EventDateTime, mode_flag FROM weekend_filtered
    ),
    reverse_events AS (
        SELECT session_id, start_time + toIntervalMinute(rand() % 50) AS EventDateTime, mode_flag FROM weekend_filtered
    ),
    weight_events AS (
        SELECT session_id, start_time + toIntervalMinute(rand() % 59) AS EventDateTime, mode_flag FROM weekend_filtered
    ),
    error_events AS (
        -- Ошибки: ~10% сессий
        SELECT session_id, start_time + toIntervalMinute(rand() % 58) AS EventDateTime, mode_flag
        FROM weekend_filtered
        WHERE rand() % 10 = 0
    )
SELECT
    toDate(EventDateTime) AS EventDate,
    EventDateTime,
    1 + (session_id % 3) AS CartId,
    1 AS LineId,
    CASE WHEN mode_flag = 0 THEN 'Hand' ELSE 'Auto' END AS Mode,
    EventType,
    Zone,
    ReverseState,
    WeightKg,
    Overload,
    ErrorMessage,
    '192.168.1.99' AS Host,
    CASE WHEN mode_flag = 0 THEN 'app' ELSE 'line-' || toString(1 + (session_id % 3)) END AS UserOrLineId
FROM (
    SELECT session_id, EventDateTime, mode_flag, 'Connect' AS EventType, '' AS Zone, false AS ReverseState, 0.0 AS WeightKg, false AS Overload, '' AS ErrorMessage FROM connect_events
    UNION ALL
    SELECT session_id, EventDateTime, mode_flag, 'Disconnect', '', false, 0.0, false, '' FROM disconnect_events
    UNION ALL
    SELECT session_id, EventDateTime, mode_flag, 'Zone',
        CASE rand() % 7
            WHEN 0 THEN 'Up'
            WHEN 1 THEN 'NorthEast'
            WHEN 2 THEN 'NorthRightSlow'
            WHEN 3 THEN 'NorthLeftSlow'
            WHEN 4 THEN 'NorthWest'
            WHEN 5 THEN 'East'
            ELSE 'West'
        END,
        false, 0.0, false, '' FROM zone_events
    UNION ALL
    SELECT session_id, EventDateTime, mode_flag, 'Reverse', '', true, 0.0, false, '' FROM reverse_events
    UNION ALL
    SELECT session_id, EventDateTime, mode_flag, 'Weight', '', false,
        toFloat32(300 + rand() % 800),
        CASE WHEN rand() % 25 = 0 THEN true ELSE false END,
        '' FROM weight_events
    UNION ALL
    SELECT session_id, EventDateTime, mode_flag, 'Error', '', false, 0.0, false,
        CASE rand() % 3
            WHEN 0 THEN 'Таймаут ответа от ПЛК'
            WHEN 1 THEN 'Потеря связи с шлюзом МКОН-24'
            ELSE 'Ошибка записи в регистр Modbus'
        END FROM error_events
)
ORDER BY EventDateTime;

-- Проверка количества сгенерированных строк
SELECT count() AS total_rows, toDate(min(EventDateTime)) AS first_date, toDate(max(EventDateTime)) AS last_date
FROM plk_control.plk_cart_events;
