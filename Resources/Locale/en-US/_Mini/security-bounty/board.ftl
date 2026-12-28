# SPDX-License-Identifier: AGPL-3.0-or-later

# Security wanted board

security-bounty-board-title = Security Wanted Board
security-bounty-board-verb = Open wanted board
security-bounty-board-header = Wanted Board
security-bounty-board-subtitle = Security outpost
security-bounty-board-tag = SEC
security-bounty-board-wanted-count = Wanted: { $count }
security-bounty-board-order-number = Warrant #{ $number }
security-bounty-board-status-wanted = WANTED
security-bounty-board-status-redeemed = TURNED IN
security-bounty-board-reward-label = Reward
security-bounty-board-reward-tokens = { $reward } { $reward ->
    [one] security uplink token
   *[other] security uplink tokens
}
security-bounty-board-reward-credits = { $credits } credits
security-bounty-board-redeem = Turn in
security-bounty-board-select = Select
security-bounty-board-select-tooltip = Take a pinpointer to the target
security-bounty-board-redeemed-note = Reward paid
security-bounty-board-empty-title = No wanted persons
security-bounty-board-empty-desc = No pirates or Typan operatives have been spotted in the sector yet. The list updates automatically.
security-bounty-board-conditions-title = Turn-in conditions
security-bounty-board-condition-alive = • Deliver alive or dead
security-bounty-board-condition-cuffed = • In handcuffs
security-bounty-board-condition-near = • Near the board
security-bounty-board-condition-once = • One reward per target, once per round
security-bounty-board-conditions-footer = When the suspect is near the board, press Turn in on their card.
security-bounty-board-reward-note = The reward depends on the difficulty of the task, the target's role and their wealth. The target's wealth is based on their bank account, not a random roll (for Typan, Telecrystals).

# Task difficulty and target wealth
security-bounty-board-difficulty-label = Difficulty
security-bounty-difficulty-easy = Easy
security-bounty-difficulty-normal = Normal
security-bounty-difficulty-hard = Hard
security-bounty-board-wealth-label = Wealth
security-bounty-wealth-modest = Modest
security-bounty-wealth-affluent = Affluent
security-bounty-wealth-rich = Rich

# Suspect roles and their objectives
security-bounty-role-pirate = Pirate
security-bounty-role-pirate-objective = Detain a pirate deckhand spotted in the sector
security-bounty-role-pirate-first-mate = Pirate first mate
security-bounty-role-pirate-first-mate-objective = Detain the first mate of the pirate ship
security-bounty-role-pirate-captain = Pirate captain
security-bounty-role-pirate-captain-objective = Detain the pirate captain
security-bounty-role-taipan = Typan operative
security-bounty-role-taipan-objective = Detain a Typan operative spotted in the sector
security-bounty-role-taipan-officer = Typan officer
security-bounty-role-taipan-officer-objective = Detain a Typan officer
security-bounty-role-taipan-commander = Typan commander
security-bounty-role-taipan-commander-objective = Detain a Typan strike commander

# Server hints
security-bounty-redeem-success = Suspect turned in, received { $reward } { $reward ->
    [one] security uplink token
   *[other] security uplink tokens
}
security-bounty-redeem-success-credits = Suspect turned in, received { $credits } credits
security-bounty-redeem-already = The reward for this suspect has already been paid
security-bounty-redeem-not-found = This warrant is no longer valid
security-bounty-redeem-no-target = There is no detained suspect for this warrant near the board
security-bounty-redeem-too-far = The suspect must be brought right up to the board
security-bounty-redeem-not-cuffed = The suspect must be in handcuffs
security-bounty-redeem-no-access = Only security personnel can use the wanted board
security-bounty-redeem-denied = You do not have access to the wanted board
security-bounty-board-access-denied = Only security personnel can use the wanted board

# Wanted warning
security-wanted-warning-title = You are wanted!
security-wanted-warning-desc = Your location is revealed to security for 15 minutes: { $time }

# Pinpointer issue
security-bounty-select-success = Pinpointer locked onto target: { $target }
security-bounty-select-already = A pinpointer for this target has already been issued
security-bounty-select-redeemed = The reward for this suspect has already been paid
