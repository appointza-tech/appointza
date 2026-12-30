-- SAMPLE DATA for "Nearby places" (stays).
-- NOT run automatically. Run AFTER create_organisation_location_nearby_place.sql
-- (or after the app has created the table on first use).
--
-- Organisation 35, location 37 ("napz"). Address on the public site:
--   2nd Floor, 83A/7, Cuddalore Main Road, Panruti, Cuddalore, Tamil Nadu 607106.
-- These are SAMPLE places with approximate distances. The owner may edit, hide or
-- delete them in Admin > Hospitality > Nearby places.
--
-- Safe to re-run: skips a place if the same name already exists for this location.

INSERT INTO organisation_location_nearby_place
    (organisationid, organisationlocationid, name, category, distance_text, distance_km,
     travel_time_text, note, sort_order, is_visible, isactive)
SELECT 35, 37, v.name, v.category, v.distance_text, v.distance_km,
       v.travel_time_text, v.note, v.sort_order, TRUE, TRUE
FROM (VALUES
    ('Panruti Bus Stand',                 'bus_stand',       '1 km',    1.0,  '5 min drive',   'Local and mofussil buses',                 1),
    ('Panruti Railway Station',           'railway_station', '1.5 km',  1.5,  '5 min drive',   'On the Villupuram - Cuddalore line',       2),
    ('Cuddalore Main Road Market',        'shopping',        '0.5 km',  0.5,  '5 min walk',    'Shops, fruits and daily needs',            3),
    ('Panruti Town Temple',               'temple',          '1 km',    1.0,  '5 min drive',   'Sample entry - edit with your local temple', 4),
    ('Panruti Jackfruit Market',          'attraction',      '1.5 km',  1.5,  '5 min drive',   'Panruti is famous for its jackfruit',      5),
    ('Sri Siva Subramaniya Temple, Tiruvathigai', 'temple',  '22 km',   22.0, '35 min drive',  'Historic temple near Panruti',             6),
    ('Silver Beach, Cuddalore',           'beach',           '25 km',   25.0, '40 min drive',  'Beach on the Bay of Bengal',               7),
    ('Pichavaram Mangrove Forest',        'attraction',      '45 km',   45.0, '1 hr 10 min drive', 'Boating through the mangroves',        8),
    ('Pondicherry Promenade',             'attraction',      '40 km',   40.0, '1 hr drive',    'Beach road and French Quarter',            9),
    ('Local Restaurant, Panruti',         'restaurant',      '0.8 km',  0.8,  '10 min walk',   'South Indian meals',                      10),
    ('Coffee Shop, Panruti',              'cafe',            '0.6 km',  0.6,  '8 min walk',    'Tea, coffee and snacks',                  11),
    ('Government Hospital, Panruti',      'hospital',        '2 km',    2.0,  '7 min drive',   'Emergency care',                          12),
    ('ATM, Cuddalore Main Road',          'atm',             '0.4 km',  0.4,  '5 min walk',    'Cash withdrawal',                         13),
    ('Chennai International Airport',     'airport',         '190 km',  190.0,'3 hr 30 min drive', 'Nearest major airport',               14)
) AS v(name, category, distance_text, distance_km, travel_time_text, note, sort_order)
WHERE EXISTS (
        SELECT 1 FROM organisationlocation WHERE id = 37 AND organisationid = 35
      )
  AND NOT EXISTS (
        SELECT 1 FROM organisation_location_nearby_place p
        WHERE p.organisationid = 35
          AND p.organisationlocationid = 37
          AND LOWER(p.name) = LOWER(v.name)
      );
