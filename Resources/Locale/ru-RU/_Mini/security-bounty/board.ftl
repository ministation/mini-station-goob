# SPDX-License-Identifier: AGPL-3.0-or-later

# Доска розыска СБ

security-bounty-board-title = Доска розыска СБ
security-bounty-board-verb = Открыть доску розыска
security-bounty-board-header = Доска розыска
security-bounty-board-subtitle = Аванпост службы безопасности
security-bounty-board-tag = СБ
security-bounty-board-wanted-count = В розыске: { $count }
security-bounty-board-order-number = Ордер №{ $number }
security-bounty-board-status-wanted = В розыске
security-bounty-board-status-redeemed = Сдан
security-bounty-board-reward-label = Награда
security-bounty-board-reward-tokens = { $reward } { $reward ->
    [one] жетон аплинка СБ
    [few] жетона аплинка СБ
    [many] жетонов аплинка СБ
   *[other] жетонов аплинка СБ
}
security-bounty-board-reward-credits = { $credits } кредитов
security-bounty-board-redeem = Сдать
security-bounty-board-select = Выбрать
security-bounty-board-select-tooltip = Взять пинпоинтер на цель
security-bounty-board-redeemed-note = Награда выплачена
security-bounty-board-empty-title = Список розыска пуст
security-bounty-board-empty-desc = В секторе пока не замечено нарушителей из числа пиратов и Тайпана. Список обновляется автоматически.
security-bounty-board-conditions-title = Условия сдачи
security-bounty-board-condition-alive = • Доставить живым или мёртвым
security-bounty-board-condition-cuffed = • В наручниках
security-bounty-board-condition-near = • Рядом с доской
security-bounty-board-condition-once = • Одна награда на цель, один раз за раунд
security-bounty-board-conditions-footer = Когда задержанный рядом с доской, нажмите «Сдать» в его карточке.
security-bounty-board-reward-note = Награда зависит от сложности задания, роли цели и её достатка. Достаток цели считается по её банковскому счёту, а не случайно (у Тайпана: по балансу ТК).

# Сложность задания и достаток цели
security-bounty-board-difficulty-label = Сложность
security-bounty-difficulty-easy = Лёгкая
security-bounty-difficulty-normal = Обычная
security-bounty-difficulty-hard = Тяжёлая
security-bounty-board-wealth-label = Достаток
security-bounty-wealth-modest = Скромный
security-bounty-wealth-affluent = Состоятельный
security-bounty-wealth-rich = Богатый

# Роли нарушителей и задачи по ним
security-bounty-role-pirate = Пират
security-bounty-role-pirate-objective = Задержать пиратского матроса, замеченного в секторе
security-bounty-role-pirate-first-mate = Старший помощник пиратов
security-bounty-role-pirate-first-mate-objective = Задержать старшего помощника пиратского корабля
security-bounty-role-pirate-captain = Капитан пиратов
security-bounty-role-pirate-captain-objective = Задержать капитана пиратского корабля
security-bounty-role-taipan = Сотрудник Тайпана
security-bounty-role-taipan-objective = Задержать сотрудника Тайпана, замеченного в секторе
security-bounty-role-taipan-officer = Офицер Тайпана
security-bounty-role-taipan-officer-objective = Задержать офицера Тайпана
security-bounty-role-taipan-commander = Командир Тайпана
security-bounty-role-taipan-commander-objective = Задержать командира отряда Тайпана

# Подсказки сервера
security-bounty-redeem-success = Нарушитель сдан, получено { $reward } { $reward ->
    [one] жетон аплинка СБ
    [few] жетона аплинка СБ
    [many] жетонов аплинка СБ
   *[other] жетонов аплинка СБ
}
security-bounty-redeem-success-credits = Нарушитель сдан, получено { $credits } кредитов
security-bounty-redeem-already = Награда за этого нарушителя уже выплачена
security-bounty-redeem-not-found = Этот ордер больше не действителен
security-bounty-redeem-no-target = Рядом с доской нет задержанного по этому ордеру
security-bounty-redeem-too-far = Задержанного нужно доставить прямо к доске
security-bounty-redeem-not-cuffed = Нарушитель должен быть в наручниках
security-bounty-redeem-no-access = Доступ к доске розыска есть только у службы безопасности
security-bounty-redeem-denied = У вас нет доступа к доске розыска
security-bounty-board-access-denied = Доступ к доске розыска есть только у службы безопасности

# Предупреждение о розыске
security-wanted-warning-title = Вы в розыске!
security-wanted-warning-desc = В течение 15 минут ваша локация раскрыта СБ: { $time }

# Выдача пинпоинтера
security-bounty-select-success = Пинпоинтер настроен на цель: { $target }
security-bounty-select-already = Пинпоинтер на эту цель уже выдан
security-bounty-select-redeemed = Награда за этого нарушителя уже выплачена
