# Стиль для генерации: Deadlock Trainer, окно лаунчера

Выжимка `ART-BIBLE.md` для промптов. Блоки ниже вставляются дословно и правятся только вместе с bible.

## Общее

- Окно Windows-лаунчера, не игра. Стиль: «досье оккультного детектива 1940-х».
- Эталон снимков: A02 после приёмки. До неё — bible, разделы 4–8.
- Приём: на каждом снимке обычная сцена и одна невозможная вещь из тени или дыма.

| Что | Значение |
| --- | --- |
| Обводка | нет; у иконки внешний край 1 px #2B2318 |
| Снимки | генерируются серыми, потом карта градиента: 0 % #1D1811, 25 % #3B3428, 45 % #5F5644, 70 % #8D8168, 100 % #C9BD9C |
| Тон снимка | тёмная фигура, средняя тень, светлая стена или туман |
| Свет | сверху слева, тень вправо вниз; не отражать зеркально |
| Детализация | снимок называется на 128×128, шапки — на 106×104 |

## Промпт

Порядок: стилевой блок → фраза света → сюжет из bible, раздел 4 → кадр. Один вызов — одна картинка.

### Снимки A02–A10: стилевой блок

    Black and white archival photograph from a 1940s detective case file, shot on a large-format press camera, printed on matte paper. Every picture belongs to one photographer and one case. Plain documentary view at eye level, not posed, not glamorous. Two or three big tonal masses: a near-black subject, its mid-grey shadow, a pale plain wall or pale fog behind. Large calm shapes, small detail only on the subject, background reduced to a few simple silhouettes. People are anonymous: wide-brimmed dark hat, long plain coat, leather gloves, face turned away or lost in shadow. Real cloth, leather, brass, paper and smoke; fine film grain, two or three thin scratches. A photograph, not a 3D render, not an illustration, not a film poster. Neutral greyscale, no sepia, no colour. No text, letters, numbers, signs, logos, religious symbols, watermark, border or frame.

### Снимки A02–A10: фраза света

    Light: one hard bare lamp from the upper left, slightly in front of the subject, neutral white, casting a single crisp shadow to the lower right; no fill light, no second source, no coloured light, no glow, no lens flare.

### Доска A01: стилевой блок и фраза света

    Straight-on photograph of a large old cork pinboard in muted dark walnut brown, close to #6F5437, filling the whole frame with no perspective. Very fine even cork grain, matte, low contrast, a few faint pinholes. The whole centre is empty and calm. A few plain 1940s desk objects appear only at the outer edges, each cut off by the picture edge: a strip of dark wooden frame, a corner of a blank card, a brass pin, the end of a magnifier handle. A photograph, not a 3D render, not an illustration. No text, letters, numbers, signs, logos, religious symbols, watermark, red string, photographs or people.

    Light: soft even lamp light from the upper left, neutral white, low contrast, short soft shadows to the lower right; no hotspot, no vignette, no glow.

### Иконка A11: стилевой блок

    Flat cut-paper emblem made of three solid colours: cream #F8F1DE, near-black brown #1D1811 and red #C23524. Bold simple geometric shapes, sharp edges, one thickness for all gaps, no gradients, no texture, no shadows, no outline, not a 3D render. Upright, seen straight on, centred, filling 90 percent of a square canvas, on a plain solid magenta #FF00FF background. No text, letters, numbers, logos, religious symbols or watermark.

### Фраза кадра

- A02–A06: `Landscape 3:2 frame. The subject and its shadow fit inside the central square; the left and right sixths hold only quiet background.`
- A07–A10: `Square frame. One object group in the lower three quarters; the top fifth is plain background.`
- A01: `Landscape 8:5 frame. Objects stay within the outer tenth of the frame.`

## Генерация

| Что | Значение |
| --- | --- |
| Инструмент | Gemini, запускает владелец; модель и дату заполняет исполнитель |
| Стилевой референс | принятый A02 в каждом вызове A03–A10: «style, tone and light only, not composition» |
| Не писать | high detail, 8k, masterpiece, cinematic, dramatic, epic, noir movie poster; имена людей, игр, студий, марок |
| Размеры файла | A01 2880×1800; A02–A06 1536×1024; A07–A10 640×640; A11 1024×1024 PNG |
| Брак сразу | буквы, лишние пальцы, лицо анфас, знак генератора, рамка вокруг снимка, две лампы |

## Выдача в проект

- Сдача: `Docs/Art/handoff/<дата>-<пакет>/` с `MANIFEST.md`; строка в `Docs/Art/ai-asset-log.md`; затем приёмка.
- Имена: `a01-board`, `a02-aim`, `a03-deny`, `a04-parry`, `a05-combo`, `a06-movement`, `a07-stats`, `a08-matches`, `a09-results`, `a10-settings`, `a11-icon`.
- Рамку снимка, булавку, нить, тень и подпись рисует код.

## Принятые работы

| Файл | Дата | Инструмент | Заметка |
| --- | --- | --- | --- |
