using Neo3dEngine;

namespace ManagementGrid.Content;

/// <summary>Пять основных позиций решётки Блейка–Моутон (1964) и их связь со стилями и методами управления.</summary>
public static class StyleCatalog
{
    public static readonly ManagementStyle[] All =
    [
        new()
        {
            Code = "1.1", Production = 1, People = 1,
            Name = "Обеднённое управление",
            LewinStyle = "Либеральный (попустительский)",
            Essence = "Минимум усилий, лишь бы сохранить должность. Ни задача, ни люди руководителя не интересуют.",
            LeaderPosition = "Сбоку от группы, почти не участвует.",
            Methods = "Почти никаких: формальная отчётность, редкие просьбы. Контроля нет.",
            MethodsShort = "Почти никаких: формальная отчётность, просьбы",
            InfluenceForm = "Рекомендация, просьба.",
            Reality = "«Отсиживающий» начальник в бюрократическом офисе; отдел, где все ждут пятницы.",
            LightMetaphor = "Полумрак и слабый свет сбоку: путь никто не освещает.",
            Outcome = "Низкий результат, апатия, текучка.",
            Color = new Color(150, 150, 160),
            SpotLight = 0f, SoftLight = 0f, SideLight = 1f,
            LeaderOffset = new Vector3(0.2f, 0f, 2.1f),
            TeamRadius = 1.15f, Climate = 0.02f, Disorder = 1f,
            SoftColor = new ColorF(0.6f, 0.6f, 0.7f),
        },
        new()
        {
            Code = "1.9", Production = 1, People = 9,
            Name = "Загородный клуб",
            LewinStyle = "Либеральный (доброжелательный)",
            Essence = "Главное — комфорт и хорошие отношения. Задача уходит на второй план.",
            LeaderPosition = "Внутри группы, «свой человек».",
            Methods = "Социально-психологические: похвала, поддержка, общие встречи, корпоративы. Экономических и распорядительных почти нет.",
            MethodsShort = "Социально-психологические: похвала, поддержка, общие встречи",
            InfluenceForm = "Просьба, совет, рекомендация.",
            Reality = "Дружный отдел без KPI; семейный бизнес, где «своих не увольняют».",
            LightMetaphor = "Тёплый мягкий свет вокруг людей, а прожектора на задачу нет.",
            Outcome = "Людям хорошо, сроки и план срываются.",
            Color = new Color(90, 160, 255),
            SpotLight = 0f, SoftLight = 0.75f, SideLight = 0f,
            LeaderOffset = new Vector3(0.25f, 0f, 0.25f),
            TeamRadius = 0.7f, Climate = 0.75f, Disorder = 0.35f,
            SoftColor = new ColorF(1f, 0.7f, 0.4f),
        },
        new()
        {
            Code = "5.5", Production = 5, People = 5,
            Name = "Середина пути",
            LewinStyle = "Смешанный (демократический + авторитарный)",
            Essence = "Компромисс: план выполнить, людей не перегрузить. Нормально, но без прорыва.",
            LeaderPosition = "На границе группы.",
            Methods = "Всех трёх понемногу: регламенты и отчётность + премии по показателям + общие встречи.",
            MethodsShort = "Все три понемногу: регламенты + премии + встречи",
            InfluenceForm = "Согласование, консультация.",
            Reality = "Типичная крупная компания или госучреждение: «как у всех».",
            LightMetaphor = "Прожектор вполсилы и мягкий свет вполсилы.",
            Outcome = "Стабильный средний результат.",
            Color = new Color(255, 215, 70),
            SpotLight = 0.5f, SoftLight = 0.5f, SideLight = 0f,
            LeaderOffset = new Vector3(0.95f, 0f, 0f),
            TeamRadius = 0.85f, Climate = 0.3f, Disorder = 0.2f,
            SoftColor = new ColorF(1f, 0.9f, 0.7f),
        },
        new()
        {
            Code = "9.1", Production = 9, People = 1,
            Name = "Власть — подчинение",
            LewinStyle = "Авторитарный",
            Essence = "Результат любой ценой. Люди — ресурс. Решения принимает один, возражения не принимаются.",
            LeaderPosition = "Вне группы, над ней.",
            Methods = "Организационно-распорядительные: приказы, регламенты, контроль сроков, дисциплинарные меры. Из экономических — штрафы и лишение премии.",
            MethodsShort = "Организационно-распорядительные: приказы, контроль, взыскания; штрафы",
            InfluenceForm = "Обязательное предписание: приказ, запрет.",
            Reality = "Армия, МЧС, аврал на производстве, кухня фастфуда в час пик.",
            LightMetaphor = "Один жёсткий прожектор от руководителя: вся власть в одной точке, резкие тени.",
            Outcome = "Быстро и чётко, но инициатива подавлена, климат холодный.",
            Color = new Color(255, 70, 60),
            SpotLight = 1f, SoftLight = 0f, SideLight = 0f,
            LeaderOffset = new Vector3(1.5f, 1.3f, 0f),
            TeamRadius = 0.8f, Climate = 0.04f, Disorder = 0f,
            SoftColor = new ColorF(1f),
        },
        new()
        {
            Code = "9.9", Production = 9, People = 9,
            Name = "Командное управление",
            LewinStyle = "Демократический",
            Essence = "Высокий результат через вовлечённость: цели общие, сотрудники участвуют в решениях.",
            LeaderPosition = "В центре группы.",
            Methods = "Социально-психологические (участие в решениях, наставничество, обратная связь) + экономические (участие в прибыли, система показателей) + необходимый минимум регламентов.",
            MethodsShort = "Социально-психологические + экономические + минимум регламентов",
            InfluenceForm = "Согласование, консультация, убеждение.",
            Reality = "Сильные IT-команды, Agile/Scrum, проектные офисы.",
            LightMetaphor = "Несколько мягких источников со всех сторон: свет идёт от каждого.",
            Outcome = "Высокий результат и благоприятный климат. Идеал по Блейку–Моутону.",
            Color = new Color(80, 230, 120),
            SpotLight = 0f, SoftLight = 1f, SideLight = 0f,
            LeaderOffset = Vector3.Zero,
            TeamRadius = 0.85f, Climate = 0.6f, Disorder = 0.1f,
            SoftColor = new ColorF(0.85f, 1f, 0.9f),
        },
    ];
}
