================================================================================
POLAR RC3 GPS READER & DECODER (C# / .NET Framework 4.8)
================================================================================

KUVAUS (FI)
-----------
Tämä Windows Forms -sovellus lukee harjoitustiedostoja suoraan Polar RC3 GPS
-urheilukellosta USB HID -väylän kautta ja purkaa tallennetut .bin-raakapaketit
luettavaan muotoon ilman virallista Polar WebSync -ohjelmistoa.

Ominaisuudet:
- Harjoitusten lataus suoraan kellosta USB-kaapelilla (.bin-tiedostoiksi)
- B3-otsikkotietojen purku (laji, päivämäärä, kesto, matka, sykkeet, kalorit, korkeus)
- Aikasarjan ja GPS-avainkehysten (DMS 1/600000 deg) purku sekuntikohtaiseksi .xml-tiedostoksi
- Automaattinen reittikartan (_map.png) piirto OpenStreetMap- ja OSRM-reitityksellä
- Reitin avaus suoraan Google Mapsiin oletusselaimessa

Tekniset muistiinpanot jatkokehittäjille:
- Kellon USB HID -tunnisteet: VID_0DA4 & PID_0006
- Harjoituksen B3-lohkon aikasarja alkaa tavusta 0x1A2 (418) tai heti
  synkronointitunnisteen FF-00-00-00-00-00-00 + kanavamaski (esim. 0x7F) jälkeen.
- Alkuperäinen 56-bittinen GPS-avainkehys on muodossa:
  [8b LonDeg][20b LonMin*10000][8b LatDeg][20b LatMin*10000] (MSB-first),
  ja myöhempiä avainkehyksiä edeltää usein 0xE7 / 0xC7 -tunnistetavu.
- Kellon muistin tyhjennys suositellaan tekemään suoraan kellon omasta valikosta
  (Tiedostot -> Poista tiedostoja -> Kaikki tiedostot).

Lisenssi:
- Vapaa lähdekoodi (Public Domain / MIT). Saa käyttää, muokata ja jatkokehittää
  täysin vapaasti ilman rajoituksia.

--------------------------------------------------------------------------------

DESCRIPTION (EN)
----------------
A standalone Windows Forms application (.NET Framework 4.8) for reading workout
files directly from a Polar RC3 GPS sports watch over USB HID and decoding the
proprietary .bin files into XML and route maps without Polar WebSync.

Features:
- Direct USB HID workout download from Polar RC3 GPS (.bin raw dumps)
- Uncompressed B3 header parsing (sport, date/time, duration, distance, HR, calories, altitude)
- Bitstream & 56-bit DMS GPS keyframe decoding into per-second .xml files
- Automatic route map rendering (_map.png) using OpenStreetMap tiles & OSRM road snapping
- Direct route preview in Google Maps via default web browser

Notes for Contributors:
- USB HID IDs: VID_0DA4 & PID_0006
- B3 time-series stream starts at byte 0x1A2 (418) or right after the sync header
  FF-00-00-00-00-00-00 + channel mask byte (e.g., 0x7F; bit 0x40 indicates GPS).
- 56-bit initial DMS GPS lock format (MSB-first):
  [8b LonDeg][20b LonMin*10000][8b LatDeg][20b LatMin*10000].
- Memory clearing is intentionally left to the watch's built-in menu to avoid
  unintended EEPROM/flash corruption.

License:
- Free & open to use, modify, and redistribute (Public Domain / MIT).
================================================================================
