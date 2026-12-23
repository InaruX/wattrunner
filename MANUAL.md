# Manual de Wattrunner

Cómo se usa cada parte y de dónde sale cada dato. Para instalarlo, mira el [README](README.es.md).

**Tus datos** se guardan en `%LOCALAPPDATA%\Wattrunner`. Si creas una carpeta `data` junto al programa, se guardan ahí. En este manual es «la carpeta de datos», y en ella están los archivos que se nombran, como `energia.json`.

- [Empezar](#empezar)
- [Pestaña PC](#pestaña-pc)
- [Modos y ventiladores](#modos-y-ventiladores)
- [Consumo y precio de la luz](#consumo-y-precio-de-la-luz)
- [Pestaña Juegos](#pestaña-juegos)
- [Pestaña Internet](#pestaña-internet)
- [Pestaña Cine](#pestaña-cine)
- [Pestaña Casa](#pestaña-casa)
- [Pestaña Servidor](#pestaña-servidor)
- [De dónde sale cada dato](#de-dónde-sale-cada-dato)
- [A qué se conecta](#a-qué-se-conecta)
- [Si algo falla](#si-algo-falla)
- [Para quien compila](#para-quien-compila)

## Empezar

### Ajustes

Un menú por tema a la izquierda y sus opciones a la derecha. Se guarda todo junto; un rombo marca los menús con cambios sin guardar.

**Arrancar con Windows** está en Ajustes, Arranque. Copia el programa a `C:\Program Files\Wattrunner` y crea la tarea programada «Wattrunner», que lo abre oculto y con permisos. Al actualizar o recompilar, quita y vuelve a poner la casilla. Al quitarla se borra la tarea; la carpeta de Archivos de programa puedes borrarla a mano.

### Qué pestañas salen

PC siempre. Juegos e Internet, si están marcadas en Ajustes, Módulos. Las otras, además, cuando están conectadas:

- **Cine:** con Jellyfin conectado o YouTube activado.
- **Casa:** con la dirección y la clave de Home Assistant.
- **Servidor:** con la dirección y la clave de Pulse.

Todas se conectan desde Ajustes, así que no hace falta ver la pestaña para configurarla.

### Fondo de pantalla

Un fondo de Wallpaper Engine con las mismas pestañas que la ventana.

1. En Ajustes, Fondo de pantalla, pulsa **Instalar el fondo**.
2. En Wallpaper Engine, elige **Wattrunner** entre tus fondos instalados y ponlo en el monitor que quieras.
3. Deja Wattrunner en marcha: el fondo solo dibuja lo que él lee. Puedes cerrar su ventana y sigue junto al reloj. Para cerrarlo del todo, clic derecho en su icono y Salir.

- En el panel de Wallpaper Engine se cambian la pestaña que sale al arrancar, la lluvia, el tamaño y los huecos para la barra de tareas y los iconos. Cada monitor puede enseñar una pestaña distinta.
- Un fondo no recibe el teclado, así que no lleva buscador. Su botón Ajustes abre una ventana solo con los ajustes.
- La rueda del ratón mueve sus listas. Wallpaper Engine no se la pasa, así que la lee Wattrunner, y solo con el ratón sobre una lista del escritorio.
- Recibe los datos por `127.0.0.1:47613`, solo dentro de este PC y con una clave propia. No lo publiques en el Workshop: `clave.js` lleva esa clave.
- Al actualizar Wattrunner, vuelve a instalar el fondo para que cambie también.

### Fondo en reposo

Tras 10 minutos sin ratón, teclado ni mando, el fondo cambia los paneles por la hora, el tiempo y lo que suena. Si hay un aviso de temperatura, disco o conexión, también sale. Vuelve al mover el ratón. No se pone con un vídeo de YouTube abierto en Cine. Los minutos se eligen en Ajustes, Fondo de pantalla; con «Nunca» se apaga.

### Colores

En Ajustes, Aspecto, Tema de color. En «Con tus colores» se eligen dos: el principal, para los botones y los vatios, y el segundo, para la gráfica y la lluvia. Si uno es muy oscuro, se aclara para que se lea. «Cambiar cada color» deja cambiar cualquiera de los 21 encima del tema elegido (`COLORS`, en `ui\temas.js`); ahí no se aclara ninguno, solo se avisa si se lee mal.

### Idioma

Español o inglés, en Ajustes, Aspecto. «El de Windows» pone español si Windows está en español, catalán, gallego o euskera, e inglés en los demás casos.

- Los textos en inglés están en `ui\en.js`. `node --expose-internals tools\textos.js` avisa si falta alguno.
- `errores.log` se escribe siempre en español.

## Pestaña PC

Cada pieza lleva lo suyo en su panel: uso, temperatura, consumo, velocidad y ventiladores. La temperatura se pone naranja o roja si es alta.

Los ventiladores de la placa llevan el nombre que les da su programa. Para poner otro, pulsa sobre el nombre; si lo dejas vacío vuelve el de antes.

Al pasar el ratón:

- **Consumo:** el desglose entero y la carga de la fuente. «Resto» junta discos, RAM, calor de la fuente y, si se cuentan, los monitores.
- **Un disco:** modelo, lectura, escritura y ocupación.
- **El título «Programas»:** los totales de los abiertos y los que van en segundo plano.

La lupa de Programas abre el buscador (solo en la ventana: el fondo no recibe el teclado).

### Mover las cajas

El botón de los cuadros, junto a Ajustes, abre la edición de la pestaña PC:

- **Mover:** arrastra una caja sobre otra. En el centro se cambian; en un borde se pone a ese lado. También vale pulsar una caja y después dónde va.
- **Tamaño:** arrastra los huecos entre las cajas.
- **Quitar y poner:** «Quitar» en cada caja; las quitadas salen arriba para volver a ponerlas.
- **Como viene** recupera la distribución del principio. Nada cambia hasta «Guardar».

La ventana y el fondo de pantalla comparten la distribución. En ventanas estrechas las cajas van una debajo de otra.

### Sonido

En el panel PC, bajo el consumo: lo que suena, con pausa, anterior, siguiente y barra de tiempo, y el volumen de cada programa.

- La canción la publica el navegador o el reproductor en Windows, igual que en las teclas multimedia. No se leen las pestañas ni se guarda nada.
- Si suenan varias cosas, manda la que Windows considera principal.
- El navegador tiene un solo volumen para todas sus pestañas.
- Un programa sale en la lista cuando ha usado el sonido. El altavoz de la izquierda lo silencia.

### WhatsApp, Telegram y Claude

En el panel PC del fondo, bajo la lista de programas, cada uno en su pestaña. Son sus webs oficiales, en ventanas aparte encajadas en el hueco.

- Empieza **tapado**. «Mostrar chats» los abre, «Tapar» los esconde y «Ampliar» pone en grande el que estés viendo; al pulsar fuera vuelve a su sitio.
- Se tapan solos al bloquear el PC o tras 10 minutos sin ratón, teclado ni mando. Se cambia en Ajustes, Chats. YouTube no se toca.
- Con los chats abiertos el panel crece. Se ve la lista o la conversación, como en el móvil, con una flecha arriba a la izquierda para volver.
- La primera vez cada uno pide vincular el móvil con un código QR. Las sesiones se guardan en `whatsapp` y `telegram`: quien tenga esas carpetas puede entrar en tus chats, así que no las compartas.
- Corren sin permisos de administrador. Wattrunner no lee los mensajes: solo cuántos hay sin leer, si lo dice el título de la página.
- Cada uno se abre la primera vez que se muestra y sigue abierto, aunque tapado, para contar lo que hay sin leer. Gasta unos 300 MB cada uno.
- El tamaño de la letra se cambia con Ctrl y la rueda sobre los chats, y se recuerda.
- La vista estrecha de WhatsApp la pone `ui\whatsapp-vista.js`. Si un día WhatsApp cambia su página y deja de ir, se verá como la web normal. Telegram trae la suya.
- **Claude** va en la tercera pestaña y se entra con tu cuenta. Su sesión se guarda en `claude`.
- Se quedan en su sitio aunque un juego a pantalla completa pause el fondo.
- Para desvincular: en el móvil, Dispositivos vinculados (WhatsApp) o Ajustes, Dispositivos (Telegram).

WhatsApp está siempre en silencio: su web toca un sonido con cada mensaje aunque no tenga permiso para avisar. Solo suena mientras escuchas un audio, ves un vídeo o hay una llamada en curso (`ui\whatsapp-sonido.js`). Una llamada entrante tampoco suena.

### Avisos en las pestañas

Un punto en la pestaña indica que algo va mal; al pasar el ratón dice qué y desde cuándo. Naranja: conviene mirarlo. Rojo: grave. Al abrir la pestaña queda solo el borde, y desaparece cuando se arregla.

- **PC:** temperaturas altas durante 20 segundos (los mismos límites que colorean el panel), RAM por encima del 97 % o un disco al 96 %.
- **Internet:** sin respuesta de 1.1.1.1 ni de 8.8.8.8 en 4 intentos seguidos. Se mira cada 10 segundos.
- **Servidor:** no responde, Pulse no acepta la clave (se repite solo cada 10 minutos), un servicio apagado, un disco con mala salud o casi lleno. Se pregunta a Pulse cada minuto y hacen falta 3 lecturas malas seguidas. Un servicio que lleva más de 3 días apagado deja de avisar (`servicios.json`).

### El tiempo

Junto a la hora sale la temperatura; al pulsarla se abre la previsión por horas y de 7 días. La ciudad se escribe en Ajustes, El tiempo. Si no se indica país o provincia, se prefiere la del país puesto en Windows.

Los datos son de Open-Meteo, gratis y sin cuenta, y se renuevan cada 15 minutos. Solo se le envían el nombre de la ciudad y sus coordenadas redondeadas. Sin ciudad no se conecta.

### Batería del mando

Al encender un mando de Xbox, su batería sale en la barra de arriba, junto a la hora. En rojo si queda poca.

- Windows solo da cuatro niveles (llena, media, baja y casi vacía), no un porcentaje.
- Con el mando apagado no se muestra nada. Si está enchufado, pone «Por cable».
- Recién encendido puede poner «Leyendo…» unos segundos, hasta que el mando manda su primer dato.

### Batería de ratón, teclado y cascos

Sale arriba, junto a la del mando, y avisa al llegar al 15 %. Se quita en Ajustes, Sensores.

- Razer con su adaptador: se le pregunta al aparato. Con Synapse abierto no se le pregunta, salvo que elijas «Preguntar aunque su programa esté abierto».
- Logitech con adaptador Unifying, Bolt o Lightspeed. Algunos solo dan una medida aproximada.
- Bluetooth: los que dan su batería a Windows.
- Los cascos con adaptador USB propio casi nunca la dan.
- Si el aparato está dormido se deja su último dato durante media hora.

### Batería (portátiles)

Sale en Consumo solo si el PC es un portátil con batería. Enseña la carga, el tiempo que queda y los tres programas que más gastan, con los minutos que se ganarían al cerrarlos. Mientras va con batería no se suma gasto de luz; se cuenta al cargarla.

### Apagar y reiniciar

Los dos botones de arriba a la derecha. Siempre piden confirmación, y la pregunta se quita sola a los 15 segundos.

- No se fuerza nada: si un programa tiene algo sin guardar, Windows lo avisa antes de cerrar.

## Modos y ventiladores

### Modos: Silencio, Normal y Máximo

Se eligen en el panel Consumo. Lo que cambia cada uno se ajusta en Ajustes, Modos.

- **Silencio** quita el turbo, pone un tope al procesador (2,5 GHz los núcleos rápidos, 2 GHz los otros), baja las pantallas a 60 Hz y deja la gráfica al 70 % de lo que puede gastar.
- **Normal** es lo que tengas en Windows. Al abrir Wattrunner siempre se empieza aquí.
- **Máximo** da prioridad a la velocidad del procesador y no duerme núcleos. La gráfica se queda como viene de fábrica, salvo que subas su tope. En juegos se nota poco.
- Con un juego abierto, Silencio solo limita la gráfica: menos calor y ruido a cambio de algunos FPS. Al salir vuelve entero. Se puede quitar en Ajustes, y entonces al abrir un juego vuelve a Normal.
- **Ventiladores:** Silencio pone a los de la placa la curva «Silenciosa»; Máximo pone «Fresca» a los de la placa y la gráfica. Mandan sobre las elegidas en Ajustes, Ventiladores, hasta volver a Normal. Silencio no toca los de la gráfica, que en reposo ya se paran solos. Se puede quitar en Ajustes, Modos, y vale para lo mismo que las curvas: placas ASUS con Armoury Crate y gráficas NVIDIA.
- El tope de la gráfica solo funciona con NVIDIA y permisos de administrador. Cada una tiene un mínimo y un máximo puestos por su fabricante.
- Silencio puede ponerse solo tras un rato sin ratón, teclado ni mando, y se quita al volver. No salta con un vídeo a la vista, en una llamada, con un juego abierto ni si el procesador está trabajando.
- Al cerrar Wattrunner o apagar el PC todo vuelve a como estaba. Usa un plan de energía propio y temporal, así que tus planes no se tocan. Lo que había se apunta en `ahorro.txt` y, si el PC se apaga de golpe, se recupera al arrancar.

### Curvas de los ventiladores

En Ajustes, Ventiladores. Sin tocar nada, todos siguen como venían, salvo en Silencio y Máximo.

| Ventiladores | Cómo se cambian | Qué temperatura siguen |
|---|---|---|
| De una placa ASUS | `src\BoardFans.cs` se lo pide al servicio de ventiladores de Armoury Crate | La del procesador |
| De una gráfica NVIDIA | `src\GpuFans.cs`, con su controlador (NVML) | La de la gráfica |
| De otras placas, AMD, iCUE y L-Connect | No se puede desde aquí: en la BIOS o en su programa | |

- **Placa:** se usa solo la orden que no guarda, así que Armoury Crate conserva lo suyo y al reiniciar el PC vuelve solo. La curva la lleva la placa, aunque Wattrunner se cierre. La de antes se apunta en `ventiladores.json` para devolverla.
- **Gráfica:** la velocidad la va poniendo Wattrunner. Mientras tanto hay un segundo proceso que se los devuelve si Wattrunner se cierra de golpe o se cuelga. No se baja del mínimo del fabricante.
- La velocidad nunca baja del 20 % y a 90 °C es siempre la máxima. La gráfica también va al máximo en su temperatura de peligro.
- La bomba no se toca, ni la que se marque como bomba en Ajustes, Sensores.
- Es una conexión que ASUS no documenta: una actualización de Armoury Crate puede romperla. Entonces los ventiladores siguen con lo de Armoury Crate.
- No pongas curvas a la vez en otro programa. Si Wattrunner ve que se las cambian varias veces, lo deja y avisa.

## Consumo y precio de la luz

### De dónde sale cada vatio

| Parte | Cómo se obtiene |
|---|---|
| Procesador | Medido: contador de energía interno del procesador |
| Gráfica | Medido: sensor de cada tarjeta, incluye sus ventiladores. Con varias se suman. La integrada no se suma: ya va contada en el procesador |
| Placa y ventiladores | Estimado: 20 W fijos (placa y USB), ventiladores según RPM y un 10 % de la CPU por su alimentación |
| SSD y RAM | Estimado según actividad |
| Calor de la fuente | Calculado con la curva 80 Plus de la fuente elegida en Ajustes |

Si la fuente tiene USB y dice lo que entrega, ese es el total: la placa se queda con lo que no es procesador, gráfica, memoria ni discos. La potencia y la certificación salen del modelo. Una medida menor que la de procesador y gráfica juntos se descarta.

Sin esa conexión, que es lo normal, el total es un cálculo con margen de error, que la app muestra.
Para saber la cifra exacta haría falta un medidor de enchufe.

Los vatios de cada programa son un reparto: lo que CPU y GPU suben por encima del reposo, según cuánto usa cada uno.

### Precio de la luz

En Ajustes, Tarifa de la luz, se elige el tipo. El coste se suma con el precio de cada momento.

| Tipo | Para quién | Qué hay que poner |
|---|---|---|
| Un solo precio | Tarifas iguales todo el día | Precio, moneda e impuestos |
| Por tramos horarios | Punta y valle, noche, fin de semana o temporadas | Cada tramo con sus horas, días, meses y precio, y el del resto del tiempo |
| Por horas, según el mercado europeo | Tarifas que siguen al mercado, en unas 40 zonas de Europa | Zona, lo que suma la compañía e impuestos |
| Regulada de España (PVPC) | La tarifa regulada | El IVA |

- En Historial, «Luz» enseña las horas de hoy y las de mañana. La regulada sale sobre las 20:30; la del mercado, a primera hora de la tarde.
- La regulada la publica Red Eléctrica (apidatos.ree.es) y vale para toda España menos Ceuta y Melilla. Se le suman el impuesto de la electricidad (5,11 %) y el IVA.
- El mercado europeo lo publica Energy-Charts.info, para uso personal. Va sin cuenta ni clave.
- Reino Unido e Irlanda no tienen precio por horas: allí se usan los tramos.
- La parte fija de la factura no se cuenta. En tarifas por escalones se pone el precio del escalón habitual.
- Barata o cara es un 15 % por debajo o por encima de la media del día.
- Sin Internet se usan los últimos precios guardados (`precios.json`). El coste de cada día se guarda en `costes.json`.

### Gasto de luz por meses

Se abre al pulsar «Últimos 30 días», en Consumo. Solo cuenta el tiempo con Wattrunner abierto.

- Cuanto más fuerte es el color de un día, más gastó.
- La comparación con el mes anterior usa los mismos días de cada mes. Si faltan datos, lo dice.
- La previsión parte de la media diaria del mes.
- Se guardan los kWh de cada día (`energia.json`) y su coste (`costes.json`).

## Pestaña Juegos

### Diario de juego

Horas por día o mes, partidas, gasto y temperaturas. Pulsa un juego para abrir su ficha, con todo lo suyo y una gráfica por partida. «Ver solo sus partidas» deja la pestaña solo con ese juego.

La ficha compara la última partida de 10 minutos o más con lo normal en las 10 anteriores, y necesita al menos 3. Avisa con un 10 % de diferencia en FPS, 5 °C en temperaturas o un 15 % en el gasto por hora. Cambiar la calidad gráfica o la resolución también se nota ahí.

En los juegos de Steam salen además sus tres últimas noticias, y siempre un parche si lo hay entre las 15 últimas. Al pulsar una se abre en el navegador. Se piden al abrir la pestaña, como mucho cada 3 horas, y a Steam solo se le envía el número del juego. Los parches se reconocen por la etiqueta o el título que les pone cada estudio: alguno puede salir como noticia normal. Se apaga en Ajustes, Juegos.

- Las partidas se apuntan solas mientras Wattrunner esté en marcha, aunque la pestaña no esté a la vista. Da igual desde dónde se abra el juego.
- Las de menos de 2 minutos no cuentan. Si reabres el juego antes de 10 minutos, sigue la misma partida.
- El gasto es el del PC entero durante la partida, con el precio de la luz de ese momento.
- Reconoce los juegos de Steam, los de carpetas llamadas `Games`, los de la Store y los que Windows tiene como juegos. De League of Legends cuenta las partidas, no el cliente.
- «Steam» enseña las horas totales que Steam guarda en este PC, también de antes del diario.
- Todo queda en `partidas.json`. No se envía a ningún sitio.

### FPS

Mientras juegas salen en el panel Gráfica: los del último segundo y el mínimo, que es el del 1 % de fotogramas más lentos de los últimos 10 segundos. El diario guarda la media de cada partida, contando solo cuando el juego está delante.

- Windows avisa de cada fotograma que se manda a la pantalla (ETW, `src\FrameWatch.cs`) y Wattrunner los cuenta. No entra en el juego ni le pone nada encima. Solo escucha mientras hay una partida.
- Hace falta que el motor tenga permisos de administrador, como cuando arranca con Windows.
- Wallpaper Engine tiene que seguir activo con un juego a pantalla completa. Si está en «Pausar», los números se quedan quietos, aunque el diario los apunta igual.

### Guía, límite y evolución de cada juego

- **Guía:** en Juegos, el botón «Guía» abre en el centro del fondo la web que hayas puesto para el último juego (o el que elijas en «Tus juegos») en Ajustes, Juegos. Si no hay ninguna, abre una búsqueda en DuckDuckGo, igual que «Buscar otra». Al cambiar de pestaña se queda donde estaba; «Cerrar guía» la cierra. No descarga archivos y lo que guarda el navegador queda en `guia`.
- **Qué lo frena:** bajo los FPS, en el panel Gráfica. Es una estimación con los últimos segundos: gráfica al 93 % o más, límite de la gráfica; FPS muy parejos, un tope puesto (sincronización vertical o límite del juego); un núcleo al 85 % o más, límite del procesador.
- **Evolución:** al pulsar un juego, «FPS» y «Grados» muestran la media de sus últimas 40 partidas del periodo elegido.

### Lanzador

Bajo «Tus juegos». Un clic abre el juego o programa, también desde el fondo.

- Aparecen solos los juegos de Steam (con su carátula) y los demás juegos con acceso en el menú Inicio. Los jugados hace menos salen primero.
- Para quitar juegos o añadir programas: **Elegir**, o Ajustes, Juegos.
- Si falta un juego: Ajustes, Juegos, **Buscar en mis discos**. Salen los que parecen juegos; al escribir se busca entre todos los ejecutables, por nombre o carpeta. **Elegir archivo…** sirve para señalarlo a mano. Luego, **Guardar ajustes**.
- El buscador no mira las carpetas de Windows, las de otros usuarios ni los discos externos o de red. Se para a los 90 segundos.
- Un programa que falte tiene que tener acceso directo en el menú Inicio. La lista se renueva cada 10 minutos.
- Todo se abre con tus permisos normales, no con los de administrador de Wattrunner.

## Pestaña Internet

Velocidad del PC, respuesta del router y de Internet, programas que usan la red y anuncios bloqueados.

- La respuesta es un ping por segundo al router y a `1.1.1.1`, o a la dirección que pongas en Ajustes, solo mientras miras esta vista.
- Lo que usa cada programa lo cuenta Windows y necesita permisos de administrador. Se separa Internet de la red de casa. No se mira qué webs visitas.
- Los anuncios salen de AdGuard Home. Se pone en Ajustes el mismo usuario con el que entras; se guarda cifrado en `adguard.dat` y solo se usa para leer.
- La gráfica de velocidad enseña lo que se está usando, no el máximo de tu línea: para eso está «Medir» (ver «Prueba de velocidad»).

### Prueba de velocidad

En Internet, «Medir» baja y sube datos durante unos 17 segundos con el programa oficial de Speedtest, de Ookla, y un servidor cercano, y guarda el resultado en `velocidad.json`.

La gráfica enseña las últimas 24 pruebas: azul la bajada y rosa la subida. Con 4 pruebas o más, dice si la última bajada es la habitual; en naranja si está un 15 % o más por debajo de la media de las anteriores.

- Speedtest no va incluido, porque su licencia no deja repartirlo. Si compilas tú, descárgalo de speedtest.net/apps/cli y pon `speedtest.exe` en una carpeta `lib\`. Sin él se mide con speed.cloudflare.com.
- Solo mide cuando se pide. En una conexión muy rápida cada prueba puede usar varios GB.
- Si Speedtest falla, mide con speed.cloudflare.com, que limita los datos por hora: si se agotan, dice a qué hora se puede repetir. Una prueba frenada no se guarda.
- La licencia de Speedtest solo permite uso personal, no comercial: speedtest.net/about/eula.
- «Respuesta con la red ocupada» es lo que tarda Internet mientras se descarga a tope. Si sube mucho, los juegos darán tirones cuando alguien descargue en casa.
- Mide lo que llega a este PC: si alguien está usando la conexión a la vez, saldrá menos. Los resultados se quedan aquí, pero Ookla recibe el de cada prueba, la IP y un identificador del equipo: speedtest.net/about/privacy.

## Pestaña Cine

### Jellyfin

Las últimas películas y series añadidas a Jellyfin, su ficha y lo que tienes a medias. Al pulsar un cartel se abre en Jellyfin.

- Se conecta con la Conexión rápida: Wattrunner enseña un código y tú lo apruebas en Jellyfin. No se escribe ninguna contraseña.
- La clave que devuelve Jellyfin se guarda cifrada en `jellyfin.dat`; el fondo no la recibe. Se quita en Ajustes, Cine, con Desconectar.
- Solo lee, y solo mientras miras esta vista. Lo visto y lo que está a medias es del usuario que aprobó el código.

### YouTube

En la pestaña Cine, botón «YouTube»: ocupa el hueco de las carátulas. «Volver a Jellyfin» lo quita y pausa el vídeo.

- Al cambiar de pestaña el vídeo sigue sonando. También sigue a la vista si un juego a pantalla completa pausa el fondo.
- El botón de pantalla completa de YouTube llena el hueco, no el monitor entero.
- Se puede usar sin cuenta. Si entras con la tuya, la sesión se guarda en `youtube`: no compartas esa carpeta.

## Pestaña Casa

### Home Assistant

El plano de la casa con sus luces, un termómetro y las cámaras que elijas.
Las cámaras se renuevan cada pocos segundos y más rápido al ampliarlas; no es vídeo continuo.

- La clave se pone en Ajustes. Se guarda cifrada para tu usuario de Windows en `ha.dat` y el fondo no la recibe.
- Las luces, las cámaras y el plano se ponen en Ajustes, Casa. Para mover una luz: «Colocar luces», en la pestaña Casa. Las imágenes se leen de la carpeta `/local` de Home Assistant. Si falta la del plano, las luces salen en una lista.
- En Wallpaper Engine, «Vista al arrancar» elige qué muestra cada monitor.

### El PC en Home Assistant

Wattrunner envía cada 30 segundos consumo, energía, temperaturas, uso, bomba y si el PC está encendido. Aparece como el aparato «PC».
Solo envía: Home Assistant no puede controlar el PC, y no se mandan los programas abiertos.

- Se activa o se quita en Ajustes, Casa, «Enviar consumo y temperaturas de este PC».
- Si quitas Casa en Ajustes, Módulos, tampoco se envía nada.
- Si borras el aparato en Home Assistant, no se vuelve a crear solo. Para crearlo de nuevo, quita la casilla, guarda y vuelve a ponerla.
- Si se va la luz de golpe, Home Assistant se queda con el último dato hasta que vuelvas a encender.

## Pestaña Servidor

CPU, RAM, temperaturas, discos y servicios de un servidor Proxmox. Los que fallan salen primero. Al pulsar uno se abre su web.

- Usa una clave de Pulse con solo el permiso `monitoring:read`, guardada cifrada en `pulse.dat`. No puede cambiar nada en el servidor.
- «En marcha» quiere decir que el contenedor está encendido, no que su web responda.
- En una máquina virtual, como Home Assistant, la RAM es la «reservada»: Proxmox cuenta también la caché. Su uso real se ve dentro de ella.
- Los servicios nuevos aparecen solos. Su nombre y su web se ponen en Ajustes, Servidor, y su icono es un PNG con su nombre en la carpeta `logos`.

## De dónde sale cada dato

Wattrunner no instala ni usa ningún controlador. Hasta la 0.12 usaba PawnIO; desde la 0.13, no.

| Dato | De dónde sale |
|---|---|
| Uso, velocidad y vatios del procesador, RAM usada, discos y red | Windows |
| Gráfica | Windows y el controlador de su fabricante |
| Temperatura de los discos | Windows. Algunos SATA solo la dan con permisos de administrador |
| Concentradores, líquidas y fuentes con USB | El aparato |
| Temperatura del procesador, de la placa y de la RAM, y ventiladores de la placa | Armoury Crate, iCUE, L-Connect, HWiNFO o AIDA64, el que esté abierto |

- Lo último no se puede leer desde un programa normal: el procesador y la placa solo se lo dan a un controlador. En un PC sin ninguno de esos programas no sale, y el panel Procesador lo explica.
- No todos dan todo. Ajustes, Sensores, pone qué da cada uno.
- `src\Cards.cs` lee las gráficas, `src\Drives.cs` los discos y la batería, y `src\Hid.cs` habla con los aparatos USB. Las Intel no dan los vatios, y el punto más caliente solo sale en las AMD.
- Los nombres que se pusieron a los ventiladores antes de la 0.13 se conservan en placas ASUS con chip Nuvoton (`src\FanNames.cs`).

### Datos de los programas de cada marca

`src\Programas.cs` pregunta a los programas abiertos por lo que ya han leído. Solo se usan consultas; lo único que se cambia, y solo si se elige una curva o un modo, son las curvas de los ventiladores. Lo que se lee directamente manda; el programa pone lo que falta, o da los ventiladores de su marca si ve más.

- **iCUE:** la conexión local que usa para sus complementos (Qt Remote Objects). Antes de preguntar se comprueba qué ofrece; si ha cambiado, no se le pregunta nada. Enseña los módulos de RAM por turnos, así que cada lectura se guarda un minuto.
- **Armoury Crate:** el servicio de sensores que instala. Necesita permisos de administrador.
- **L-Connect 3:** la web local que atiende a su propia ventana.
- **HWiNFO y AIDA64:** su memoria compartida, que se activa en sus ajustes. La gratuita de HWiNFO se para a las 12 horas.

Salvo la memoria compartida de HWiNFO y AIDA64, no son conexiones oficiales y pueden cambiar. NZXT CAM, Gigabyte y MSI no se sabe que ofrezcan ninguna: de NZXT y Gigabyte se lee el aparato; de MSI, nada. En `programas.txt`, en la carpeta de datos, queda la lista de sensores que da cada uno, sin identificadores: sirve para saber por qué falta un dato en otro PC.

### Concentradores, refrigeraciones y fuentes con USB

`src\Ventiladores.cs` lee el aparato por USB, sin cambiarle nunca nada:

- **Con su programa abierto no se le manda nada.** Se escucha lo que contesta a su programa, porque Windows entrega cada respuesta a todos los que lo tienen abierto.
- **Con su programa cerrado** se le pregunta, si admite preguntas sin cambiarlo de modo: fuentes HXi, RMi y NZXT E, Commander Pro, Uni Fan, Uni Fan TL, Galahad II, HydroShift, Ryujin, Aorus Waterforce, Riing y NZXT Kraken. Las Kraken X mandan sus datos solas. Los demás de Corsair necesitan iCUE abierto.
- **Commander Pro con iCUE abierto y fuentes NZXT con CAM abierto:** contestan sin decir a qué, así que escuchar no sirve. Solo se leen si se elige «Preguntar aunque su programa esté abierto».
- **Fuentes HXi y RMi con iCUE abierto:** se oye lo que iCUE les pregunte. Si no les pregunta nada, sale el aviso y hace falta esa misma opción.
- **iCUE LINK:** qué hay en cada puesto solo se sabe cuando iCUE lo pregunta, al arrancar. Se recuerda en `concentradores.json`.
- **No se pueden leer:** los inalámbricos de Lian Li (L-Wireless), los Flex por USB, el primer Uni Hub, las fuentes Corsair AXi y los Corsair Hydro antiguos. Se avisa de que están.
- **Hasta la 0.15 se leían y ahora no:** NZXT Grid+ V3, Aqua Computer, Arctic, el controlador de Razer y las refrigeraciones y la fuente de MSI. Sus datos salen si los da HWiNFO o AIDA64.

Los datos de cada protocolo salen de [FanControl.LianLi](https://github.com/lewisgibson/FanControl.LianLi), [FanControl.CorsairLink](https://github.com/EvanMulawski/FanControl.CorsairLink), [liquidctl](https://github.com/liquidctl/liquidctl) y los controladores de Linux. No se usa su código.

### Temperatura de la memoria

La dan iCUE, Armoury Crate, HWiNFO o AIDA64, el que esté abierto. Casi todos los DDR5 llevan sensor; de los DDR4, solo algunos. Se quita en Ajustes, Sensores, y debajo de esa casilla pone de qué programa sale.

### Varias gráficas

La principal es la elegida en Ajustes, Sensores; en automático, las tarjetas van antes que las integradas y luego NVIDIA, AMD e Intel. De ella salen el historial de temperatura y uso, el diario de juego y lo que va a Home Assistant. Las integradas de AMD se reconocen por el nombre, que no lleva modelo de tarjeta.

## A qué se conecta

Nada se envía a los autores. Cada conexión sale solo si usas esa función:

| Función | Con quién habla | Qué se envía |
|---|---|---|
| El tiempo | Open-Meteo | El nombre de la ciudad y sus coordenadas redondeadas |
| Precio de la luz por horas | Red Eléctrica o Energy-Charts.info | La fecha y la zona |
| Prueba de velocidad | Ookla (Speedtest) o Cloudflare | Datos de prueba. Ookla recibe además el resultado y un identificador del equipo |
| Respuesta y avisos de conexión | 1.1.1.1 y 8.8.8.8 | Un ping |
| Noticias de los juegos | Steam | El número de cada juego |
| Guía de un juego | La web que pongas o DuckDuckGo | El nombre del juego |
| Chats, Claude y YouTube | Sus webs oficiales | Lo que hagas en ellas |
| Home Assistant, Pulse, Jellyfin y AdGuard Home | La dirección que pongas | Tu clave de ese servicio y, si lo activas, los datos del PC a Home Assistant |

Cualquier web a la que te conectas ve tu dirección IP.

## Si algo falla

- Los fallos se apuntan en `errores.log`, también los de la ventana y el fondo. Al pasar de 1 MB empieza otro y el anterior queda en `errores-antes.log`.
- Los datos se guardan de golpe y con la versión anterior al lado (`.copia`). Si un apagón estropea un archivo, se recupera esa copia y el dañado queda como `.danado`.
- Para empezar de cero con un archivo de datos, cierra Wattrunner y borra también su `.copia`.
- Si fallan los sensores, se vuelven a abrir solos. Si Wattrunner se cierra de golpe, Windows lo abre otra vez a los 15 segundos (con «Arrancar con Windows» activado). Tras tres caídas en 10 minutos deja de intentarlo: ábrelo a mano.

## Para quien compila

- `compilar.ps1` crea el programa en `app\`. Cierra antes Wattrunner.
- `publicar.ps1` prepara el ZIP para repartir y se niega si encuentra datos personales. En `privado.txt` se ponen las palabras propias que tiene que buscar, una por línea; ese archivo no se sube.
- El número de versión está en `VERSION`, y lo que cambia en cada una, en [CAMBIOS.md](CAMBIOS.md).
- Speedtest no va incluido. Si lo quieres en tu copia, pon `speedtest.exe` en una carpeta `lib\`.
