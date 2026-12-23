# Cambios

Cada versión tiene tres números: grande.mediano.pequeño.

- Pequeño (0.1.0 → 0.1.1): arreglos y retoques, sin funciones nuevas.
- Mediano (0.1.1 → 0.2.0): hay algo nuevo.
- Grande (0.9.0 → 1.0.0): cambia algo que obliga a volver a configurar, o es la primera versión terminada.

Mientras empiece por 0, es una versión de prueba.

## 0.16.4

Dos arreglos que salieron al probarlo en un Windows recién instalado.

- La ventana se abre centrada. Antes, en pantallas pequeñas, una parte quedaba fuera.
- Si el PC no da los datos de sus módulos de memoria, sale la que ve Windows en vez de «0 GB RAM-0».

## 0.16.3

El programa no cambia.

- El README y los créditos dicen que Wattrunner se ha creado con inteligencia artificial.

## 0.16.2

El programa funciona igual.

- Wattrunner se reparte con la licencia GPL-3.0. El texto va en LICENSE, también en la copia instalada.

## 0.16.1

Arreglos de una revisión de seguridad y privacidad.

- programas.txt ya no guarda el número de serie de los discos que da HWiNFO.
- errores.log pone %USERPROFILE% en vez de la carpeta del usuario, que lleva su nombre.
- Con permisos de administrador solo se usa el WebView2 instalado para todo el equipo. Si solo lo tiene tu usuario, abre su instalador como administrador.
- Las DLL de Windows se cargan solo de la carpeta de Windows.
- Las direcciones de los servicios admiten una carpeta, como `https://casa/jellyfin`, y no guardan el usuario ni la clave que lleven escritos.
- Si un ventilador con curva desaparece de la placa, los demás siguen con la suya.
- Si no se pueden guardar los ajustes, lo dice la ventana, con el motivo.
- Al arrancar con Windows se copian a Archivos de programa solo los archivos de Wattrunner, no lo que haya al lado.
- El README recomienda instalarlo en `C:\Program Files\Wattrunner`.
- El control antes de publicar mira también los nombres de quien guarda, los archivos borrados, las fusiones, las direcciones .local y .lan y los metadatos de las fotos.

## 0.16.0

- Todo el código es propio: ya no lleva ninguna biblioteca de otros. Lee las gráficas, los discos, la batería y los aparatos USB hablando con Windows y con el controlador de la gráfica, y abre su ventana sin la biblioteca de Microsoft.
- Las temperaturas de los discos salen sin permisos de administrador, salvo en algunos SATA.
- Lee también las refrigeraciones NZXT Kraken con código propio.
- Deja de leer directamente NZXT Grid+ V3, Aqua Computer, Arctic, el controlador de Razer y lo de MSI. Sus datos salen si los da HWiNFO o AIDA64.
- La memoria de la gráfica ya no cuenta la que se reserva el controlador: sale algo más baja que antes.
- Al actualizar se quitan las bibliotecas de la copia instalada.

## 0.15.3

El programa no cambia.

- El README explica para qué sirve cada pestaña y cómo se conecta: Home Assistant, Jellyfin, YouTube, Proxmox, AdGuard Home y los chats.

## 0.15.2

El programa no cambia.

- El README está en inglés, con capturas en inglés. El español pasa a README.es.md.

## 0.15.1

El programa no cambia. Es la documentación, preparada para GitHub.

- README nuevo: qué hace, qué necesitas, cómo se instala, se actualiza y se quita, y qué se puede leer en cada PC.
- El resto pasa a MANUAL.md, ordenado por temas, con una tabla de a qué se conecta cada función.
- Capturas con datos inventados, en docs.
- Aclarado qué dos archivos de LibreHardwareMonitor llevan licencia GPL-2.0.

## 0.15.0

- Nuevo: los modos cambian también los ventiladores. Silencio baja los de la placa con la curva «Silenciosa». Máximo sube los de la placa y la gráfica con «Fresca».
- Mientras el modo está puesto, manda sobre la curva que hayas elegido. Al volver a Normal vuelve la tuya, o lo que hubiera.
- Silencio no toca los de la gráfica: sin curva ya se paran solos en reposo.
- Se puede quitar en cada modo, en Ajustes, Modos.

## 0.14.0

Vuelven las curvas de los ventiladores, sin ningún controlador.

- Nuevo: en Ajustes, Ventiladores, se elige cómo sube cada uno con la temperatura: Silenciosa, Equilibrada, Fresca o una dibujada a tu gusto. «Ver cuál es» lo pone unos segundos al máximo.
- Los de una placa ASUS se piden a Armoury Crate, sin cambiar lo que haya guardado allí. La curva la sigue la propia placa.
- Los de las gráficas NVIDIA, con su propio controlador. Con curva no se paran en reposo.
- A 90 °C van siempre al máximo. La bomba no se toca. Al quitar la curva o cerrar Wattrunner vuelven a como estaban, también después de un cierre de golpe.
- Si un ventilador se para o lo mueve otro programa, se deja como estaba y sale un aviso.
- Las curvas de la 0.12 no se conservan: hay que elegirlas otra vez.

## 0.13.1

- Arreglado: al actualizar desde una versión anterior quedaban en Archivos de programa las piezas de PawnIO que ya no se usan. Ahora se quitan.

## 0.13.0

Wattrunner ya no usa PawnIO ni ningún otro controlador, y no instala nada.

- Cambio: la temperatura del procesador, la de la placa, la de la RAM y los ventiladores de la placa los dan Armoury Crate, iCUE, L-Connect, HWiNFO o AIDA64, el que tengas abierto. Sin ninguno no salen, y el panel Procesador lo explica.
- Nuevo: de HWiNFO, AIDA64 e iCUE se leen también el procesador, la placa y sus ventiladores.
- Cambio: la velocidad del procesador la da Windows, por separado para los núcleos rápidos y los eficientes.
- Quitado: las curvas de los ventiladores. Sin un controlador, la placa no deja cambiarlas con Windows abierto.
- Quitado: elegir qué sensor es la temperatura de la placa. Ahora se muestra o no.
- Los nombres puestos a los ventiladores se conservan en placas ASUS con Armoury Crate.
- PawnIO no se desinstala solo, por si lo usa otro programa. Se quita desde las aplicaciones de Windows.

## 0.12.1

Segunda revisión completa del programa. No hay funciones nuevas.

- Arreglado: al apagar o reiniciar el PC con Silencio o Máximo puesto, Windows se quedaba en ese modo hasta volver a abrir Wattrunner. También se perdía el último minuto de consumo y la partida en curso.
- Arreglado: tras tres reinicios seguidos del PC en 10 minutos, Wattrunner no arrancaba solo.
- Arreglado: si el PC pasaba de dos gráficas a una con Wattrunner abierto, el panel Gráfica dejaba de actualizarse.
- Arreglado: con dos gráficas iguales, o dos discos sin letra, el aviso de temperatura o de disco lleno podía no salir nunca.
- Arreglado: desde el fondo de pantalla no se abrían las noticias de los juegos.
- Arreglado: si el navegador integrado fallaba, la ventana se quedaba en blanco.
- Arreglado: algunos ventiladores salían «al 0 %» mientras giraban, y al ponerles una curva bajaban un momento.
- Arreglado: un juego recién instalado podía no contar en el diario hasta reiniciar Wattrunner.
- Arreglado: al añadir un juego con el buscador no salía «Cambios sin guardar».
- Arreglado: en Windows con una región poco común, la aplicación podía no abrirse.
- Con la pestaña Casa quitada en Módulos ya no se envía nada a Home Assistant.
- La lista del lanzador se vuelve a leer antes si falla, y AIDA64 e iCUE aguantan mejor los datos raros.
- Retoques: tiempos como «1 h 60 min», el punto de la gráfica de Historial fuera de su sitio y varios textos.

## 0.12.0

- Nuevo: tres modos en el panel Consumo. Silencio baja el procesador, las pantallas y ahora también la gráfica; Máximo da prioridad a la potencia. Sustituyen al botón Ahorro.
- Nuevo: Silencio puede seguir puesto al jugar. Entonces solo se limita la gráfica.
- Nuevo: curvas para los ventiladores de la placa, en Ajustes, Ventiladores. Cada uno puede llevar la suya. La bomba no se toca.
- Nuevo: batería de ratón, teclado y cascos sin cable, arriba, con aviso si queda un 15 % o menos.

## 0.11.0

- Nuevo: la ficha de cada juego de Steam enseña sus últimas noticias y parches. En «Tus juegos» sale una marca si hay algo desde tu última partida. Se apaga en Ajustes, Juegos.
- Nuevo: el fondo se pone en reposo tras un rato sin usar el PC. Los paneles dejan paso a la hora, el tiempo y lo que suena, y vuelven al mover el ratón. Los minutos se eligen en Ajustes, Fondo de pantalla.

## 0.10.0

- Nuevo: ficha de cada juego. Al pulsar un juego en «Tus juegos», o el botón Ficha de la última partida, salen sus horas, partidas, FPS, temperaturas y lo que ha costado en luz, con una gráfica por partida.
- La ficha compara la última partida con las anteriores y avisa si ha ido con menos FPS, más caliente o gastando más de lo normal.
- Para ver solo las partidas de un juego, ahora se pulsa «Ver solo sus partidas» en su ficha.

## 0.9.0

- Nuevo: buscador de juegos que no salen solos, en Ajustes, Juegos. Busca ejecutables en los discos y propone los que parecen juegos. También se puede buscar por nombre o elegir el archivo a mano.
- Los juegos añadidos así salen en el lanzador con su icono, se les puede cambiar el nombre y cuentan en el diario de partidas.
- Arreglado: con la ventana estrecha desaparecían los botones pequeños, como «Añadir» y «Quitar» en Ajustes.

## 0.8.0

- Nuevo: Wattrunner pide también sus datos a los programas de cada marca, si están abiertos. Solo pregunta, nunca les cambia nada:
  - iCUE: temperatura, consumo, voltajes y latencias de la RAM, ventiladores, bomba, líquido y fuente.
  - Armoury Crate: temperatura de la RAM, del VRM, del chipset y de las sondas de la placa.
  - L-Connect: ventiladores y temperatura del procesador.
  - HWiNFO y AIDA64: temperatura de la RAM, del VRM, del chipset y del líquido, si se activa su memoria compartida.
- La temperatura de la RAM sale aunque no se pueda leer directamente, si la da alguno de ellos. Con iCUE, HWiNFO o AIDA64 no hacen falta permisos de administrador.
- La fuente enseña lo que entra del enchufe y cuánto se aprovecha, cuando iCUE lo dice.
- En Ajustes, Sensores, pone qué da cada programa, y se puede apagar.

## 0.7.2

- La gráfica de Historial se abre en Temperatura, no en Vatios.
- Arreglado: la temperatura de la memoria RAM podía no salir si otro programa, como iCUE, usaba a menudo la conexión con los módulos. Ahora lo vuelve a intentar.
- Arreglado: el componente que habla con la placa para leer la RAM era antiguo. Tenía fallos en placas AMD y en Intel, y le faltaban las X299.
- El modelo de cada módulo se lee ahora del propio módulo.
- Si la temperatura de la RAM no sale, en Ajustes, Sensores aparece también un detalle técnico para averiguar por qué.

## 0.7.1

Revisión completa del programa. No hay funciones nuevas.

- Arreglado: Cine no enseñaba nada con las cuentas de Jellyfin conectadas desde la 0.2.0.
- Arreglado: si faltaba una imagen del plano, la pestaña Casa entera daba error. Ahora lo avisa, las luces salen en una lista y la imagen se vuelve a buscar sola.
- Arreglado: desde el fondo de pantalla no se abría la web de los servicios del servidor con espacios o acentos en el nombre.
- Arreglado: si se borraba el PC en Home Assistant, no había forma de volver a enviarlo desde Ajustes. Ahora basta con quitar la casilla, guardar y ponerla otra vez.
- Arreglado: al apagar el diario de juego se podía perder una partida reabierta hacía poco, y un archivo del diario a medias impedía abrir la aplicación.
- Arreglado: con el precio de la luz por horas, si el de hoy no estaba publicado se quedaba en «Leyendo el precio de hoy…».
- Arreglado: al cambiar un disco USB por otro seguía saliendo el modelo del primero.
- Arreglado: al reabrirse los sensores se quedaba memoria sin liberar.
- Entrar con Google en los chats, Claude y YouTube vale para las direcciones de todos los países.
- Los nombres de los programas de Windows cambian al cambiar de idioma, y el aviso de la clave de Pulse sale traducido.
- Con la ventana muy estrecha y las seis pestañas, los botones de apagar y reiniciar ya no se salen.
- Las licencias de las bibliotecas van junto al programa, como dice «Acerca de».

## 0.7.0

- Los ventiladores de la placa se llaman como en Armoury Crate (conectores de placas ASUS con chip Nuvoton) o como los hayas llamado en Fan Control. Solo se leen sus archivos.
- En los concentradores, cada ventilador lleva el número de su conector, como en su programa, aunque haya huecos libres. Antes se contaban seguidos.
- Con dos concentradores iguales, se distingue de cuál es cada ventilador.
- El nombre de un ventilador se cambia pulsando sobre él en el panel. En Ajustes, Sensores se pueden quitar todos los nombres puestos a mano.
- El modelo del procesador y el de la gráfica salen en el título de su panel.
- Los nombres puestos a mano en iCUE y L-Connect no se leen: no se conoce dónde los guardan.
- Se pueden cambiar todos los colores, 21 en total: fondos, bordes, botones, textos, color principal, cada pieza, los avisos y la lluvia. En Ajustes, Aspecto, «Cambiar cada color».
- Los cambios van encima del tema elegido, se ven al momento y se pueden quitar uno a uno o todos a la vez. También valen con fondo claro.
- Avisa si un texto se lee mal o si dos líneas de la gráfica se confunden.
- La barra de la ventana y la flecha de volver de WhatsApp siguen los colores elegidos.

## 0.6.1

- Temperatura de la RAM: biblioteca nueva, que reconoce mejor los módulos DDR5 y no se queda esperando si otro programa ocupa el bus.
- Si los módulos no salen a la primera, se vuelven a buscar solos. Antes solo se intentaba unos segundos al arrancar.
- Ajustes, Sensores dice cuántos módulos se leen o por qué no sale su temperatura, y tiene un botón para buscar otra vez.
- Arreglado: con el panel a tu gusto y los chats activados, la ventana daba un error al abrirse.

## 0.6.0

- Panel a tu gusto: el botón de los cuadros, junto a Ajustes, deja mover las cajas de la pestaña PC, cambiar su tamaño y quitar las que sobran. «Como viene» lo deja como al principio. También desde el fondo de pantalla.
- Temas de color: ciberpunk, azul hielo, rojo, morado y uno con tus dos colores. Cambian también la lluvia y el fondo de pantalla.
- Gasto de luz por meses: un calendario con los kWh y el dinero de cada día, la comparación con el mes anterior y cuánto saldrá este mes. Se abre al pulsar «Últimos 30 días».
- Primera vez guiada: cinco pantallas para elegir qué ver, la fuente, la tarifa, la ciudad y los colores, con un dibujo de cómo queda. Se repite desde Ajustes, Acerca de.
- Batería, solo en portátiles: carga, tiempo que queda y qué programas la gastan más, con los minutos que se ganan al cerrarlos. Probado con una batería simulada.
- Fuentes de alimentación con USB: Corsair HXi y RMi, NZXT E y MSI MEG Ai1300P. Se ven su temperatura, su ventilador y los vatios que entrega. Con esa medida el consumo total deja de ser una estimación de piezas y baja el margen de error.
- Temperatura de la memoria RAM, si los módulos llevan sensor.
- Temperatura del líquido y de las sondas de las refrigeraciones y concentradores de Corsair, Lian Li, NZXT y Aqua Computer.
- En Historial, Temperatura salen también la memoria, el líquido y la fuente, con línea discontinua, si el PC tiene ese sensor.
- Marcas nuevas: ASUS Ryujin II y III, Gigabyte Aorus Waterforce y Thermaltake Riing.
- Avisos de temperatura para la memoria, el líquido y la fuente, con sus límites en Ajustes, Sensores.
- Abrir la ventana justo después de cerrarla ya no da el error de WebView2.
- Las fuentes, refrigeraciones y concentradores están probados con aparatos simulados, todavía no con los de verdad.

## 0.5.0

- Todas las gráficas del PC. Con dos o más, el panel enseña una ficha para cada una y el consumo suma todas. La que va dentro del procesador sale sola si tiene una pantalla conectada. Se elige en Ajustes, Sensores.
- Ventiladores conectados a los concentradores de Corsair (iCUE) y Lian Li (L-Connect), y a los controladores de NZXT, Arctic, Aqua Computer, MSI y Razer. Solo se leen. Probado con aparatos simulados, todavía no con los de verdad.
- Si un concentrador se reconoce pero no se puede leer, el panel Procesador dice por qué.
- Los datos de los paneles Procesador y Gráfica ya no se cortan en pantallas estrechas.

## 0.4.0

- Ya no hay que instalar nada aparte: PawnIO, el controlador de los sensores, va incluido y se instala solo la primera vez, sin Internet.

## 0.3.1

- Icono nuevo: un chip con un rayo.

## 0.3.0

- Si falta PawnIO, el controlador de los sensores, una pantalla ofrece instalarlo. Con «Ahora no» queda un aviso en el panel Procesador y en Ajustes, Sensores.

## 0.2.0

- Cine, Casa y Servidor solo salen cuando están configuradas. Todas se conectan desde Ajustes.
- Toda la aplicación y el fondo de pantalla, en español o en inglés.
- Tarifa de la luz para cualquier país: un solo precio, tramos horarios o precio por horas del mercado europeo. Sigue la regulada de España.
- Lo de Casa, Servidor y Juegos se configura en Ajustes.
- Página Módulos para encender o apagar cada parte y página Sensores para elegir los de tu placa.
- El fondo de Wallpaper Engine se instala con un botón.

## 0.1.0

Primera versión.
