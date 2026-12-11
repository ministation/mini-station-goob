ore-silo-ui-title = Material Silo
ore-silo-ui-label-clients = Machines
ore-silo-ui-label-mats = Materials
ore-silo-ui-connect-all = Connect all
ore-silo-ui-connect-all-tooltip = Connects every compatible machine in range to this silo.
ore-silo-ui-disconnect-all = Disconnect all
ore-silo-ui-disconnect-all-tooltip = Disconnects every machine from this silo.
ore-silo-ui-itemlist-entry = {$linked ->
    [true] {"[Linked] "}
    *[False] {""}
} {$name} ({$beacon}) {$inRange ->
    [true] {""}
    *[false] (Out of Range)
}
