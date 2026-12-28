-- Validate relationships and contents without sending the household document to CI logs.
SELECT count(*) = 1
FROM homes AS h
JOIN photos AS p ON p.home = h.id AND p.id = (h.state #>> '{Tasks,0,Photo}')::uuid
WHERE h.state #>> '{Tasks,0,Title}' = 'Test restore'
  AND p.body = decode('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=', 'base64')
  AND h.state #>> '{Items,0,Name}' = 'Oats'
  AND h.state #>> '{Items,0,Bought}' IS NOT NULL
  AND h.state #>> '{Tasks,1,EquipmentId}' = h.state #>> '{Equipment,0,Id}'
  AND (h.state #>> '{Tasks,1,Due}')::timestamp = timestamp '2027-06-10 10:15'
  AND h.state #>> '{Equipment,0,Days}' = '90';
