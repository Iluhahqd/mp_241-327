# 3D-модели гаража

В приложение встроены адаптированные копии моделей Sketchfab. Все четыре исходника распространяются на условиях [Creative Commons Attribution 4.0 International](https://creativecommons.org/licenses/by/4.0/). Авторы, адреса оригиналов и лицензии также записаны в `asset.extras.sources` каждого GLB.

| Файл | Исходная работа и автор | Что изменено |
| --- | --- | --- |
| Crossover.glb | [Toyota Land Cruiser LC200 (unfinished)](https://sketchfab.com/3d-models/toyota-land-cruiser-lc200-unfinished-cb08c48268a04f6d9bd5d209485ac416) от THNMOOB | Взяты кузов, моторный отсек и салон. Исправлена ориентация руля. Добавлены подножки и пол багажника. |
| Crossover.glb | [Toyota Land Cruiser J200 2017](https://sketchfab.com/3d-models/toyota-land-cruiser-j200-2017-83c6c2d57b5f4e8386100e18ca1bd9ef) от 506609 | Взяты четыре колеса и подогнаны под арки LC200. |
| Sedan.glb | [Tesla 2018 Model 3](https://sketchfab.com/3d-models/tesla-2018-model-3-5ef9b845aaf44203b6d04e2c677e444f) от Ameer Studio | Разделены кузовные панели и элементы салона. Добавлены вкладыши багажных отсеков. |
| Hatchback.glb | [FREE // Honda E (Detailed Interior) 2021](https://sketchfab.com/3d-models/free-honda-e-detailed-interior-2021-814cf3f8cfd64594b1c4f96e873c3cef) от Xlay3D | Разделены левая и правая стороны, убраны демонстрационная подложка и тень, добавлена внутренняя геометрия отсеков. |

Для всех машин уменьшена плотность сетки, перекодированы текстуры, перенастроены материалы, добавлены привязки к каталогу и осям вращения. При распространении моделей сохраните указание авторов, ссылки на работы, лицензию и сведения об изменениях. Авторы исходников не участвуют в проекте.

Геометрия служит для выбора деталей и записи результатов осмотра. Комплектация, устройство отсеков и пропорции могут отличаться от реального автомобиля. Совместимость запчастей следует проверять отдельно.

## Как повторить конвертацию

Для запуска приложения достаточно готовых файлов в `src/AutoPulse.Desktop/Assets/Cars`. Следующие действия нужны только для пересборки моделей из тех же экспортов.

1. Из коллекции [Objaverse 1.0](https://huggingface.co/datasets/allenai/objaverse) возьмите четыре GLB по идентификаторам в конце ссылок выше. Сохраните их под именами `lcin.glb`, `lc200.glb`, `tm3.glb`, `honda.glb` соответственно в каталоге AutoPulse. Другие версии экспортов могут иметь иную нумерацию узлов.
2. Установите Python 3.12, пакеты NumPy, SciPy и Pillow. Для упрощения сеток нужны Node.js и пакет meshoptimizer 1.3.0.
3. Из AutoPulse выполните команды

```sh
python -m pip install numpy scipy pillow
npm install --no-save --no-package-lock meshoptimizer@1.3.0
python tools/cars.py src/AutoPulse.Desktop/Assets/Cars
```

Ось Y направлена вверх, передняя часть вдоль +X, левая сторона по ходу движения вдоль −Z. Единица длины равна метру. До `@` в имени узла записан ключ детали из Parts, после него указана подвижная панель. Оси петель и положение водителя задаёт CarModel.
