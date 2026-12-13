ore-silo-ui-title = Хранилище материалов
ore-silo-ui-label-clients = Машины
ore-silo-ui-label-mats = Материалы
ore-silo-ui-connect-all = Подключить все
ore-silo-ui-connect-all-tooltip = Подключает все совместимые машины в радиусе действия к этому хранилищу.
ore-silo-ui-disconnect-all = Отключить все
ore-silo-ui-disconnect-all-tooltip = Отключает все машины от этого хранилища.
ore-silo-ui-itemlist-entry = { $linked ->
    [true] { "[Связано] " }
    *[False] { "" }
} { $name } ({ $beacon }) { $inRange ->
    [true] { "" }
    *[false] (Вне зоны доступа)
}
