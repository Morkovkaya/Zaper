# Лицензии сторонних компонентов

Корневой файл `LICENSE` содержит MIT License для собственного кода Zapret 2 Manager в `src/`, сценария сборки и собственных материалов проекта. Он не заменяет лицензии компонентов в `vendor/runtime/` и сторонних материалов.

Условия и уведомления сторонних компонентов находятся в `vendor/runtime/licenses/` и включаются в установщик:

- zapret2 / winws2 и Lua-библиотеки: `zapret2.txt`.
- YouTube WS retry/compensation Lua helpers from Flowseal 2.0.0: `Flowseal-wssize-MIT.txt`.
- WinDivert: `WinDivert.txt`.
- Cygwin: `Cygwin.html` со ссылками на включённые офлайн-тексты `Cygwin-COPYING.txt` (GPLv3) и `Cygwin-COPYING.LIB.txt` (LGPLv3); происхождение и источники пакетов — в `SOURCES.txt`.
- curl: `curl.txt`.
- OpenSSL: `OpenSSL.txt`.
- nghttp2: `nghttp2.txt`.
- nghttp3: `nghttp3.txt`.

Происхождение движка, библиотек, фейков и публичных списков указано в `SOURCES.txt`. Сохраняйте соответствующие лицензии и уведомления при распространении. Требования сторонних лицензий, включая предоставление исходников или способов их получения там, где это необходимо, применяются независимо от MIT для самого приложения.

Установщик размещает MIT приложения в `licenses/Zapret2Manager-MIT.txt` рядом с лицензиями зависимостей.
