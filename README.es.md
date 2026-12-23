![Wattrunner: lo que gasta tu PC, en vatios y en euros. Panel para Windows y fondo de Wallpaper Engine](docs/portada.png)

# WATTRUNNER

[English](README.md) · **Español**

Panel para Windows que enseña lo que gasta tu PC en vatios y en dinero, sus temperaturas, sus ventiladores y qué programa consume cada cosa. También puede ser un fondo de Wallpaper Engine.

![Pestaña PC con el consumo, el historial de temperaturas, el procesador, la gráfica y los programas](fondo/preview.jpg)

*Las capturas llevan datos de ejemplo.*

> **Versión de prueba.** Úsala por tu cuenta y riesgo. No instala ningún controlador. Solo cambia los ventiladores, el límite de la gráfica, el plan de energía o los Hz de las pantallas si eliges un modo o una curva, y al cerrar lo devuelve todo a como estaba.

## Qué hace

- **Consumo:** los vatios del enchufe, repartidos por pieza y por programa, y lo que cuesta al día y al mes con tu tarifa.
- **Hardware:** uso, temperatura y velocidad del procesador, las gráficas, la memoria, los discos, los ventiladores, la bomba y la fuente.
- **Modos:** Silencio, Normal y Máximo, en un botón.
- **Ventiladores:** curvas para los de placas ASUS y gráficas NVIDIA.
- **Juegos:** diario de partidas con FPS, temperaturas y gasto, lanzador y noticias de Steam.
- **Internet:** velocidad, respuesta de la conexión y qué programa usa la red.
- **Casa:** tus luces, el plano, las cámaras y el termómetro de Home Assistant, que además puede recibir los datos del PC.
- **Cine:** lo último de tu Jellyfin, y YouTube.
- **Servidor:** el estado de tu Proxmox y sus servicios, a través de Pulse.
- **Anuncios bloqueados** por tu AdGuard Home.
- **Y además:** música y volumen, el tiempo, WhatsApp, Telegram y Claude en el fondo, batería del mando, el ratón y los cascos, y cajas y colores a tu gusto.

En español y en inglés. Solo salen las pestañas que uses.

![Pestaña Juegos con el diario de partidas](docs/juegos.jpg)

![Página de Ajustes con las curvas de los ventiladores](docs/ventiladores.jpg)

## Qué necesitas

- Windows 10 u 11 de 64 bits.
- .NET Framework 4.8 y WebView2. Windows 11 ya los trae y Windows 10, casi siempre. Si falta WebView2, se descarga de [Microsoft](https://go.microsoft.com/fwlink/p/?LinkId=2124703): abre su instalador como administrador, para que sirva para todo el equipo.
- Para el fondo, [Wallpaper Engine](https://www.wallpaperengine.io).

**Para la temperatura del procesador y los ventiladores de la placa** tiene que estar abierto Armoury Crate, iCUE, L-Connect, HWiNFO o AIDA64. Windows no da esos datos a un programa normal. Sin ninguno, todo lo demás funciona igual.

## Instalar

1. Descarga el ZIP de la última versión, en **Releases**.
2. Descomprímelo entero en una carpeta fija, por ejemplo `C:\Program Files\Wattrunner`. Ahí solo puede cambiar los archivos un administrador.
3. Abre `Wattrunner.exe`. No está firmado, así que Windows puede avisar: «Más información» y «Ejecutar de todas formas».
4. Acepta los permisos de administrador. Hacen falta para los FPS, la temperatura de algunos discos, la red de cada programa y Armoury Crate. Si dices que no, funciona sin esos datos.
5. Salen cinco pantallas para dejarlo a tu gusto. Se pueden saltar.

**Para el fondo:** Ajustes, Fondo de pantalla, **Instalar el fondo**. Después elige Wattrunner en Wallpaper Engine. No lo subas al Workshop: lleva dentro una clave de tu PC.

**Para actualizar:** cierra Wattrunner (clic derecho en su icono, junto al reloj, y Salir), descomprime la versión nueva encima y ábrela. Si arranca con Windows, quita y vuelve a poner esa casilla en Ajustes, Arranque. Si usas el fondo, vuelve a instalarlo. Tus datos se conservan.

**Para quitarlo:** desmarca la casilla de arrancar con Windows, ciérralo y borra su carpeta, `C:\Program Files\Wattrunner` y `%LOCALAPPDATA%\Wattrunner`, que es donde están tus datos.

## Cómo se usa cada parte

Todo se configura en **Ajustes**, y nada se aplica hasta pulsar **Guardar ajustes**. PC sale siempre. Juegos e Internet se pueden quitar en Ajustes, Módulos. **Cine, Casa y Servidor aparecen solas cuando las conectas.**

- [PC](#pc)
- [Juegos](#juegos)
- [Internet y AdGuard Home](#internet-y-adguard-home)
- [Cine: Jellyfin y YouTube](#cine-jellyfin-y-youtube)
- [Casa: Home Assistant](#casa-home-assistant)
- [Servidor: Proxmox a través de Pulse](#servidor-proxmox-a-través-de-pulse)
- [WhatsApp, Telegram y Claude](#whatsapp-telegram-y-claude)
- [El tiempo, el precio de la luz y el aspecto](#el-tiempo-el-precio-de-la-luz-y-el-aspecto)

### PC

Consumo, historial, procesador, gráficas, memoria, discos, programas y sonido.

- **Silencio, Normal y Máximo** son botones del panel Consumo. Lo que cambia cada uno está en Ajustes, Modos.
- **Las curvas de los ventiladores** están en Ajustes, Ventiladores. Elige Silenciosa, Equilibrada, Fresca o dibuja la tuya. **Ver cuál es** pone ese ventilador al máximo unos segundos.
- **Últimos 30 días** abre un calendario con los kWh y lo que ha costado cada día.
- **Para mover las cajas,** pulsa el botón de los cuadros, junto a Ajustes: arrástralas, cambia su tamaño o quítalas.
- **Para cambiar el nombre de un ventilador,** pulsa sobre él.

### Juegos

Un diario de partidas que se rellena solo. Basta con jugar con Wattrunner en marcha: las partidas de 2 minutos o más se guardan con su duración, FPS, temperaturas y lo que han costado de luz.

- **Pulsa un juego** para ver su ficha: cómo ha ido la última partida frente a las anteriores y, en los de Steam, sus noticias y parches.
- **Lanzador:** los juegos instalados salen solos y se abren con un clic. Con **Elegir** se añaden programas o se quitan juegos.
- **Si falta un juego:** Ajustes, Juegos, **Buscar en mis discos** o **Elegir archivo…**
- **Guía** abre una web para ese juego. La tuya se pone en Ajustes, Juegos. Si no, hace una búsqueda.
- Los FPS necesitan permisos de administrador. No se mete nada en el juego.

### Internet y AdGuard Home

La velocidad en este momento, la respuesta del router y de Internet, qué programas usan la red y una prueba de velocidad con el botón **Medir**.

- **Para medir con Speedtest,** pon `speedtest.exe`, la versión de línea de comandos de [speedtest.net](https://www.speedtest.net/apps/cli), junto a `Wattrunner.exe` y acepta su licencia en Ajustes, Internet. Sin él se mide con Cloudflare.
- **Para ver los anuncios que bloquea AdGuard Home,** pon su dirección, tu usuario y tu contraseña en Ajustes, Internet. Wattrunner solo lee.

### Cine: Jellyfin y YouTube

Las últimas películas y series añadidas a tu Jellyfin, su ficha y lo que tienes a medias. Al pulsar un cartel se abre en Jellyfin.

1. En Ajustes, Cine, escribe la dirección de tu servidor, por ejemplo `http://servidor.local:8096`.
2. Pulsa **Conectar con Jellyfin**. Sale un código.
3. En Jellyfin, abre tu perfil, entra en **Conexión rápida** y escribe el código. En Wattrunner no se pone ninguna contraseña.

Si dice que la Conexión rápida está desactivada, actívala en los ajustes de tu servidor de Jellyfin.

**YouTube** no necesita servidor: se activa en Ajustes, Módulos, y se abre con su botón en esta pestaña. En el fondo se ve dentro de la pestaña y sigue sonando al cambiar a otra.

### Casa: Home Assistant

Tus luces, un termómetro y tus cámaras. Con una imagen del plano de tu casa, las luces se ven encima y se encienden y apagan pulsándolas.

1. En Home Assistant, abre tu perfil, entra en Seguridad y crea un **token de acceso de larga duración**.
2. En Ajustes, Casa, pon la dirección y el token, y pulsa **Leer mis dispositivos**.
3. Añade de las listas las luces o enchufes, las cámaras y el termómetro, y guarda.
4. **Plano, opcional:** pon la imagen en la carpeta `www` de Home Assistant y elígela aquí. Cada luz puede tener la suya: el mismo plano con esa luz encendida.
5. En la ventana de Wattrunner, abre la pestaña Casa, pulsa **Colocar luces** y arrastra cada una a su sitio. Sin plano, salen en una lista.

Wattrunner solo maneja las luces y los enchufes que añadas. Las cámaras se renuevan cada pocos segundos, y más rápido al ampliarlas. No es vídeo en directo.

**Tu PC en Home Assistant:** en esa misma página, marca **Enviar consumo y temperaturas de este PC**. Cada 30 segundos manda consumo, energía, temperaturas y uso, para usarlos en tus paneles y automatizaciones. Home Assistant no puede controlar el PC.

### Servidor: Proxmox a través de Pulse

CPU, memoria, temperaturas, discos y servicios de tu servidor Proxmox. Lo que falla sale primero. Al pulsar un servicio se abre su web.

1. Necesitas [Pulse](https://github.com/rcourtman/Pulse) en marcha y vigilando tu Proxmox.
2. En los ajustes de Pulse, en API Access, crea una clave solo con el permiso `monitoring:read`.
3. En Ajustes, Servidor, pon la dirección de Pulse y la clave.
4. **Opcional:** la web y el nombre de cada servicio, y nombres para tus discos.

Con ese permiso, Wattrunner no puede cambiar nada en el servidor.

### WhatsApp, Telegram y Claude

Sus webs oficiales, dentro de la pestaña PC del fondo.

1. Elige cuáles quieres en Ajustes, Módulos.
2. En el fondo, pulsa **Mostrar chats**. La primera vez, vincula el móvil con el código QR o entra en Claude con tu cuenta.
3. **Tapar** los esconde y **Ampliar** los pone en grande.

Se tapan solos al bloquear el PC o tras 10 minutos sin usarlo. Se cambia en Ajustes, Chats. Desde la ventana se abren aparte, en grande.

### El tiempo, el precio de la luz y el aspecto

- **El tiempo:** escribe tu ciudad en Ajustes, El tiempo. Pulsa la temperatura, junto a la hora, para ver la previsión.
- **La luz:** elige tu tarifa en Ajustes, Tarifa de la luz: un solo precio, tramos horarios, por horas según el mercado europeo o la regulada de España (PVPC). Con precios por horas, Historial tiene la vista **Luz**, con los de hoy y los de mañana.
- **Colores e idioma:** Ajustes, Aspecto. Hay temas hechos y se puede cambiar cada color.
- **Fondo en reposo:** tras 10 minutos sin usar el PC, el fondo enseña solo la hora, el tiempo y lo que suena. Se cambia en Ajustes, Fondo de pantalla.

## Qué se puede leer y cambiar

| Aparato | Leer | Cambiar |
|---|---|---|
| Procesador | Uso, velocidad y vatios. La temperatura, con uno de los programas de arriba | Con los modos |
| Gráfica NVIDIA | Todo | Límite de consumo y ventiladores |
| Gráfica AMD o Intel | Lo que dé su controlador | No |
| Placa ASUS con Armoury Crate | Temperaturas y ventiladores | Ventiladores, menos la bomba |
| Otras placas | Con HWiNFO, AIDA64 o iCUE | No |
| Corsair, Lian Li, NZXT y otros con USB | Ventiladores, líquido y fuente, según el modelo | No: en su programa |

Está probado a fondo en un solo tipo de PC: Intel, NVIDIA y placa ASUS. AMD, los portátiles y casi todos los aparatos USB se han probado con lecturas simuladas. Si algo no sale en el tuyo, cuéntalo en **Issues**.

## Privacidad

- No hay cuentas ni estadísticas de uso, y nada se envía a los autores.
- Tus datos se quedan en `%LOCALAPPDATA%\Wattrunner`. Las claves de tus servicios se cifran con tu usuario de Windows.
- Se conecta a Internet para lo que uses: el tiempo, el precio de la luz, la prueba de velocidad, las noticias de Steam y las webs que abras. Para medir y avisar si se cae la conexión, comprueba que respondan 1.1.1.1 y 8.8.8.8.
- WhatsApp, Telegram, Claude y YouTube son sus webs oficiales. Wattrunner no lee tus mensajes.

El detalle está en [el manual](MANUAL.md#a-qué-se-conecta).

## Compilar

Hace falta Visual Studio, o sus Build Tools, con el compilador de C# y el SDK de Windows 10 u 11. No descarga nada ni usa bibliotecas de otros.

```powershell
powershell -ExecutionPolicy Bypass -File .\compilar.ps1
```

El programa queda en `app\`.

| Carpeta o archivo | Qué contiene |
|---|---|
| `src\` | El motor, en C# |
| `ui\` | La pantalla, en HTML, CSS y JavaScript |
| `fondo\` | Lo que se añade para Wallpaper Engine |
| `tools\` | El icono y la revisión de los textos en inglés |
| `compilar.ps1`, `publicar.ps1` | Crean el programa y el ZIP para repartir |

## Más

- [Manual](MANUAL.md): cada pestaña, los ajustes y de dónde sale cada dato.
- [Cambios](CAMBIOS.md) de cada versión.
- [Créditos](CREDITOS.md): servicios y proyectos en los que se apoya. Todo el código es propio: no lleva bibliotecas de otros.

## Hecho con IA

Wattrunner se ha creado con inteligencia artificial: [Claude](https://claude.com/claude-code), de Anthropic, a partir de las ideas, las decisiones y las pruebas de su autor.

## Licencia

Copyright © 2026 Wattrunner. Se reparte con la [GPL-3.0](LICENSE): puedes usarlo, cambiarlo y compartirlo, y si repartes una versión tuya tienes que dar también su código con esta misma licencia. Va sin ninguna garantía.

Wattrunner no tiene relación con las marcas que nombra.
