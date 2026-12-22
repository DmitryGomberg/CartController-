CREATE DATABASE IF NOT EXISTS plk_control;

CREATE TABLE IF NOT EXISTS plk_control.plk_cart_events
(
    EventDate       Date,
    EventDateTime   DateTime,
    CartId          UInt8,
    LineId          UInt8,
    Mode            LowCardinality(String),  
    EventType       LowCardinality(String),  
    Zone            LowCardinality(String),
    ReverseState    Bool,
    WeightKg        Float32,
    Overload        Bool,
    ErrorMessage    String,
    Host            String,
    UserOrLineId    String
)
ENGINE = MergeTree()
PARTITION BY toYYYYMM(EventDateTime)
ORDER BY (CartId, EventDateTime)
SETTINGS index_granularity = 8192;



INSERT INTO plk_control.plk_cart_events
(EventDate, EventDateTime, CartId, LineId, Mode, EventType, Zone, ReverseState, WeightKg, Overload, ErrorMessage, Host, UserOrLineId)
VALUES
(toDate('2026-12-17'), '2026-12-17 10:00:00', 1, 1, 'Hand', 'connect', '', false, 0, false, '', '192.168.1.99', 'app'),
(toDate('2026-12-17'), '2026-12-17 10:05:00', 1, 1, 'Hand', 'zone', 'Up', false, 0, false, '', '192.168.1.99', 'app'),
(toDate('2026-12-17'), '2026-12-17 10:06:00', 1, 1, 'Hand', 'zone', 'NorthEast', false, 0, false, '', '192.168.1.99', 'app'),
(toDate('2026-12-17'), '2026-12-17 10:07:00', 1, 1, 'Hand', 'zone', 'None', false, 0, false, '', '192.168.1.99', 'app'),
(toDate('2026-12-17'), '2026-12-17 10:10:00', 1, 1, 'Hand', 'reverse', '', true, 0, false, '', '192.168.1.99', 'app'),
(toDate('2026-12-17'), '2026-12-17 10:15:00', 1, 1, 'Hand', 'weight', '', false, 450.5, false, '', '192.168.1.99', 'app'),
(toDate('2026-12-17'), '2026-12-17 10:20:00', 1, 1, 'Hand', 'weight', '', false, 520.0, false, '', '192.168.1.99', 'app'),
(toDate('2026-12-17'), '2026-12-17 10:25:00', 1, 1, 'Hand', 'weight', '', false, 890.0, false, '', '192.168.1.99', 'app'),
(toDate('2026-12-17'), '2026-12-17 10:30:00', 1, 1, 'Hand', 'weight', '', false, 1050.0, true, '', '192.168.1.99', 'app'),
(toDate('2026-12-17'), '2026-12-17 10:35:00', 1, 1, 'Hand', 'disconnect', '', false, 0, false, '', '192.168.1.99', 'app'),
(toDate('2026-12-17'), '2026-12-17 11:00:00', 1, 1, 'Auto', 'connect', '', false, 0, false, '', '192.168.1.99', 'line-1'),
(toDate('2026-12-17'), '2026-12-17 11:05:00', 1, 1, 'Auto', 'weight', '', false, 300.0, false, '', '192.168.1.99', 'line-1'),
(toDate('2026-12-17'), '2026-12-17 11:10:00', 1, 1, 'Auto', 'weight', '', false, 600.0, false, '', '192.168.1.99', 'line-1'),
(toDate('2026-12-17'), '2026-12-17 11:15:00', 1, 1, 'Auto', 'weight', '', false, 980.0, false, '', '192.168.1.99', 'line-1');


CREATE USER IF NOT EXISTS dashboard IDENTIFIED WITH no_password;
GRANT SELECT ON plk_control.* TO dashboard;