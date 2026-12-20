station-goal-typan-ghost-logistics-card-title = Special task «Ghost Logistics»
station-goal-typan-ghost-logistics-card-desc = Set up two caches in separate rooms. Each needs a crowbar, flashlight, bandage and meal. Stay in the sector.
station-goal-typan-ghost-logistics =
    Syndicate command directive. Site: { $station }.

    {"[bold]"}{ station-goal-typan-ghost-logistics-card-title }{"[/bold]"}
    { station-goal-typan-ghost-logistics-card-desc }

    Cargo supplies the tools. Medical and kitchen staff pack bandages and food. Label both kits as civilian freight.
    Give patrol a route description. If no one is on patrol, walk the route yourself. File a confidential inventory with both locations.

station-goal-typan-silent-research-card-title = Special task «Silent R&D»
station-goal-typan-silent-research-card-desc = Study two artifact nodes or stabilize an anomaly. Research one new technology and demonstrate a working sample to the requesting department. Stay in the sector.
station-goal-typan-silent-research =
    Syndicate command directive. Site: { $station }.

    {"[bold]"}{ station-goal-typan-silent-research-card-title }{"[/bold]"}
    { station-goal-typan-silent-research-card-desc }

    The research director takes a request from another department. The lab records results and cargo supplies materials for fabrication.
    Record the technology, the trial result and the name of the employee who accepted the sample.

station-goal-typan-rescue-drill-card-title = Special task «Countdown»
station-goal-typan-rescue-drill-card-desc = Run two evacuation drills from different rooms to medical. Take a different route on the second run. Stay in the sector.
station-goal-typan-rescue-drill =
    Syndicate command directive. Site: { $station }.

    {"[bold]"}{ station-goal-typan-rescue-drill-card-title }{"[/bold]"}
    { station-goal-typan-rescue-drill-card-desc }

    Patrol locates a volunteer and medical transports them by roller bed and scans them. If nobody volunteers, run the drill with an empty roller bed.
    Do not injure the volunteer or disable station systems. Time both runs and record the faster route.

station-goal-typan-field-rations-card-title = Special task «Field Rations»
station-goal-typan-field-rations-card-desc = Grow two edible crops. Pack three labelled rations, each with a dish made from the harvest and a drink. Stay in the sector.
station-goal-typan-field-rations =
    Syndicate command directive. Site: { $station }.

    {"[bold]"}{ station-goal-typan-field-rations-card-title }{"[/bold]"}
    { station-goal-typan-field-rations-card-desc }

    Botany saves seeds for the next crop. The cook prepares two different dishes and labels the ingredients on the packages.
    Give one ration to a crew member for tasting and store the other two. File the menu and feedback.

station-goal-typan-deep-cover =
    Syndicate command directive.
    Site: { $station }.

    Special task "Deep Cover".
    Objective: gather strategic intelligence about nearby assets without exposing Typan.

    Tasks:
    - Prepare 1-2 agents with civilian cover identities.
    - Gather data on shift cycles, logistics, security posture, and communication routes.
    - Establish a safe dead-drop chain for data transfer.
    - Return agents and materials to Typan without direct evidence.

    Requirements:
    - Exclude kidnappings and public sabotage as the primary approach.
    - In case of mission failure, deny any connection to Typan.
    - Preservation of the base is more important than completing any single subtask.

    Base secrecy has absolute priority.

station-goal-typan-sabotage =
    Syndicate command directive.
    Site: { $station }.

    Special task "Saboteur".
    Objective: infiltrate a corporate station to carry out sabotage operations.

    Tasks:
    - Equip and send two Typan crew members to the station.
    - Destroy the corporate objective or make its conditions impossible to achieve.
    - Cause minor failures in station departments, such as depressurization or disabling substations.
    - Return to Typan without being noticed.

    Requirements:
    - Use only legal medical procedures for disguise.
    - Avoid unnecessary gunfire.
    - Disable an important department: Security, Medical, or Engineering.

    Remaining undiscovered is the highest priority.

station-goal-typan-technology-theft =
    Syndicate command directive.
    Site: { $station }.

    Special task "Underground Technology Theft".
    Objective: infiltrate Science and slow down research.

    Tasks:
    - Equip and send 1-2 agents to the station.
    - Build a relationship of trust with the Research Director and Captain.
    - Steal research-point disks and resources, then covertly send them to Typan.
    - Return to Typan without being noticed.

    Stealing the server does not count as completing this task.

station-goal-typan-revolution =
    Syndicate command directive.
    Site: { $station }.

    Special task "Revolution".
    Objective: create an underground organization led by a Typan crew member and overthrow corporate authority.

    Tasks:
    - Form a secret organization from recruited corporate employees.
    - Train members in marksmanship and basic combat skills.
    - Establish a hierarchy among the organization’s members.
    - Produce medicine, weapons, and ammunition.
    - Suppress corporate Security and command.

    Requirements:
    - Keep the organization secret from all employees, including Typan crew.
    - Do not use Nanotrasen-issued equipment.
    - Typan members must not participate in firefights; they may only train and command the organization.

station-goal-typan-equipment-supply =
    Syndicate command directive.
    Site: { $station }.

    Special task "Equipment Supply".
    Objective: research and produce equipment for special forces (Interdyne, Cybersun, and Gorlex).

    Tasks:
    - Research elite hardsuits, the full firearm tree, and advanced visors.
    - Pack equipment in locked special crates (available through Trade).
    - Send the crates to SVRS.

    Requirements:
    - Each crate must contain one type of weapon.
    - Prepare the following equipment:
      - Syndicate commander hardsuit x5.
      - Syndicate medic hardsuit x5.
      - Blood-red hardsuit x10.
      - AKMS x5.
      - C-20r x10.
      - Bulldog x5.
      - Energy sword x2.

    More equipment is also accepted; quantities may be adjusted if balance requires it.

station-goal-typan-borg =
    Syndicate command directive.
    Site: { $station }.

    Special task "Borg".
    Objective: abduct an employee and turn them into a borg scout to survey corporate territory and, if possible, sabotage corporate systems.

    Tasks:
    - Abduct a Nanotrasen employee and borgify them.
    - Train the borg and create the modules it needs.
    - Send it to the station from space disguised as an ordinary borg.

    Requirements:
    - The abducted employee must not be zombified and must have a mindshield implant.

    If Typan already has a borg, borgification of an employee may be skipped.
