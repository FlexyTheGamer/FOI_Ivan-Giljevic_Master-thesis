# 0002: Web aplikacija i lokalni agent

**Status:** prihvaćeno, 31.12.2026.

## Kontekst

Preglednik ne smije pokretati programe na korisnikovom računalu, a CS2 server treba raditi kod korisnika.

## Opcije

- **Udaljeni server:** nema instalacije, ali svaki aktivni korisnik troši serverske resurse.
- **Desktop aplikacija:** jednostavno pokretanje servera, ali odstupa od teme rada (web aplikacija).
- **Web aplikacija i lokalni agent:** mali program na računalu pokreće server, a sve ostalo je na webu.

## Odluka

Web aplikacija i lokalni agent. Agent sam otvara vezu prema backendu, pa na korisnikovom računalu nije potrebno otvarati portove. Isti agent kasnije može raditi i na udaljenom serveru.

## Posljedice

- CS2 server je zasebna kopija igre (oko 60 GB). U 2. fazi treba isprobati dijeljenje velikih datoteka s postojećom instalacijom.
- Instalacija igre za igranje nikad se ne mijenja.
