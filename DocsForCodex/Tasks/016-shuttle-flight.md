# Перелёт между станцией и планетой

`SurfaceSession.Present` запускает заставку при смене места в общей сцене. Первый вход в хаб из меню проходит без перелёта. Отдельный Canvas создаётся один раз на сцену. Пока он закрывает изображение, камера пропускает отрисовку мира. Сетевой обмен и подготовка коллайдеров продолжаются.

При вылете на новую смену клиент подтверждает посадку после подготовки поверхности и минимум 2,2 секунды полёта. При долгой загрузке виден статус синхронизации, затем число готовых участников. Хост запускает таймер по готовности экипажа. Подключение к уже идущей смене не задерживает игру. Обратный перелёт занимает 2,2 секунды.

## Графика

`Assets/Scripts/UI/EclipseFlight.cs` задаёт положение, крен и направление полёта. `Assets/Resources/ShuttleFlight.shader` рисует движущийся звёздный фон, капсулу и свечение двигателей. Если меняется силуэт или кадрирование картинки, проверь обе точки привязки в вызовах Exhaust в координатах корпуса.

`Assets/Resources/PuffinTransit.png` подготовлен встроенным ImageGen по предоставленной иллюстрации челнока. Запрос для воспроизведения с тем же референсом

> Use case: background-extraction. Edit target: the user's attached TerraMorphing Puffin shuttle concept. Produce one clean transparent PNG game loading-screen cutout of THIS EXACT same low-poly shuttle in flight. Keep the same front three-quarter perspective, with the nose facing left and engines on the right, same rounded chubby egg hull, white faceted armor, curved orange dorsal stripe and orange chin, dark navy wraparound windshield with the bright cyan angular reflection, two warm round headlights, closed side hatch and its raised orange handle and cyan indicator, two stacked round jet pods on the right rear with bright cyan cores and orange trim. Preserve the clean faceted lighting and crisp bevels of the original. The only design change for flight is to retract the four landing legs and the stairs completely, leaving a smooth continuous dark belly. Remove the landing pad, ground, hangar, planet and sky. True transparent background with no background pixels, no shadows outside the ship, no borders, text, haze, stars, flames or motion lines. Engine trails will be added in-game. Keep the whole ship sharp, level, centered, filling the image with a small clear margin on all sides. Landscape 3:2 format.
