ptl-examine-status = Входной контур [color=yellow]{$input}[/color], лазер [color=red]{$output}[/color].
ptl-examine-charge = В резерве хранится [color=cyan]{POWERJOULES($charge)}[/color].
ptl-examine-earnings = Неотправленные кредиты: [color=yellow]{$unsent}[/color] [credit/]. Всего заработано: [color=yellow]{$total}[/color] [credit/]. Продано энергии: [color=cyan]{POWERJOULES($energy)}[/color].

ptl-enabled = включен
ptl-disabled = выключен
ptl-firing = ведёт огонь
ptl-idle = простаивает

ptl-ui-title = Лазер передачи энергии
ptl-ui-status = Состояние
ptl-ui-reserve = Запас энергии
ptl-ui-saturation = Насыщенность сети
ptl-ui-surplus = Доступный избыток
ptl-ui-energy-of = {POWERJOULES($amount)} / {POWERJOULES($max)}
ptl-ui-percent = {TOSTRING($value, "P0")}
ptl-ui-power = {POWERWATTS($power)}

ptl-ui-input-controls = Управление входом
ptl-ui-input-circuit = Входной контур
ptl-ui-input-level = Входная мощность
ptl-ui-input-level-value = {POWERWATTS($drawing)} / {POWERWATTS($setpoint)}

ptl-ui-output-controls = Управление выходом
ptl-ui-laser-circuit = Контур лазера
ptl-ui-output-level = Выходная мощность
ptl-ui-output-level-value = {POWERWATTS($output)} / {POWERWATTS($setpoint)}
ptl-ui-obstructed = ЛУЧ ПЕРЕКРЫТ: энергия не передаётся!

ptl-ui-enabled = Включен
ptl-ui-disabled = Выключен
ptl-ui-online = В сети
ptl-ui-idle = Простой
ptl-ui-offline = Не в сети

ptl-ui-earnings = Заработано кредитов
ptl-ui-energy-sold = Продано энергии
ptl-ui-credits = { $amount }
ptl-ui-energy = {POWERJOULES($amount)}
