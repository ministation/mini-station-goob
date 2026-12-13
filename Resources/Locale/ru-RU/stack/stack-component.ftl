### UI

# Shown when a stack is examined in details range
comp-stack-examine-detail-count =
    В стопке [color={ $markupCountColor }]{ $count }[/color] { $count ->
        [one] предмет
        [few] предмета
       *[other] предметов
    }.
# Stack status control
comp-stack-status = Количество: [color=white]{ $count }[/color]

### Interaction Messages

# Shown when attempting to add to a stack that is full
comp-stack-already-full = Стопка уже заполнена.
# Shown when a stack becomes full
comp-stack-becomes-full = Стопка теперь заполнена.
# Text related to splitting a stack
comp-stack-split = Вы разделили стопку.
comp-stack-split-halve = Разделить пополам
# Goobstation - Custom stack splitting dialog
comp-stack-split-custom = Разделить количество...
comp-stack-split-too-small = Стопка слишком мала для разделения.
# Goobstation - Custom stack splitting dialog
comp-stack-split-size = Макс.: { $size }
ui-custom-stack-split-title = Разделить количество
ui-custom-stack-split-line-edit-placeholder = Количество
ui-custom-stack-split-apply = Разделить
