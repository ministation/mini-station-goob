# FTLdiskburner
cmd-ftldisk-desc = Создаёт диск с FTL-координатами для полёта к карте, на которой находится указанный EntityID.
cmd-ftldisk-help = ftldisk [EntityID]
cmd-ftldisk-no-transform = У сущности { $destination } нет компонента Transform!
cmd-ftldisk-no-map = У сущности { $destination } нет карты!
cmd-ftldisk-no-map-comp = Сущность { $destination } каким-то образом находится на карте { $map } без компонента карты.
cmd-ftldisk-map-not-init = Сущность { $destination } находится на карте { $map }, которая не инициализирована! Убедитесь, что её безопасно инициализировать, и сначала инициализируйте карту, иначе игроки застрянут на месте!
cmd-ftldisk-map-paused = Сущность { $desintation } находится на карте { $map }, которая на паузе! Сначала снимите карту с паузы, иначе игроки застрянут на месте.
cmd-ftldisk-planet = Сущность { $desintation } находится на планетной карте { $map }, и для полёта туда потребуется FTL-точка. Возможно, она уже существует.
cmd-ftldisk-already-dest-not-enabled = Сущность { $destination } находится на карте { $map }, у которой уже есть FTLDestinationComponent, но он не включён! Включите его вручную для безопасности.
cmd-ftldisk-requires-ftl-point = Сущность { $destination } находится на карте { $map }, для полёта на которую требуется FTL-точка! Возможно, она уже существует.
cmd-ftldisk-hint = netID карты
