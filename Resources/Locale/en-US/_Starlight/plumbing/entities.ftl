# Plumbing machines entity names and descriptions
ent-PlumbingTank = plumbing tank
    .desc = Stores up to 2400u of reagents. Use tanks to buffer reagents between production stages or just store large amounts of reagents.

ent-PlumbingBuffer = plumbing buffer
    .desc = Stores up to 240u of reagents. Useful for supplying separate duct networks with its unconnected outlets.

ent-PlumbingInput = plumbing input
    .desc = A small tank you pour reagents into. Other machines pull from this. Connects in all directions.

ent-PlumbingSink = plumbing sink
    .desc = A sink connected to the plumbing network. Draw reagents from it with a container, or dump reagents into it to send them down the drain. Connects in all directions.

ent-PlumbingOutput = plumbing output
    .desc = A small tank that pulls reagents from the network. Draw from it with a container. Connects in all directions.

ent-PlumbingReactor = plumbing reactor
    .desc = Pulls target reagents in up to configured quantities from its inlet and triggers reactions. Requires power.

ent-PlumbingSmartDispenser = plumbing smart dispenser
    .desc = Pulls in all reagents from its inlets and stores up to 240u of each type. Use a labeled container to auto-dispense a matching reagent, or use a refillable container on it to manually dispense. Requires power to auto-dispense.

ent-PlumbingPillPress = plumbing pill press
    .desc = Pulls in reagents and presses them into pills or patches at a configurable dosage. Has optional mixing inlets for ratio-controlled mixing. Requires power.

ent-PlumbingFilter = plumbing filter
    .desc = Filters up to 10 specific reagents from a duct network. Filtered reagents are sent to the side outlet while other reagents passthrough.

ent-PlumbingFilterFlipped = plumbing filter
    .suffix = Flipped
    .desc = Filters up to 10 specific reagents from a duct network. Filtered reagents are sent to the side outlet while other reagents passthrough.

ent-PlumbingInlineFilter = inline plumbing filter
    .desc = Sits inline on a duct run and draws up to 10 specific reagents off it, holding 10u of each. Everything else is left on the network.

ent-PlumbingSynthesizer = plumbing synthesizer
    .desc = Generates basic reagents using power from an internal battery.

ent-PlumbingDisposal = plumbing disposal
    .desc = Pulls reagents from a south inlet into an internal 240u buffer and destroys them.

ent-PlumbingDrain = plumbing drain
    .desc = A floor drain that absorbs puddles and routes them into the plumbing network instead of disposing them.

# Plumbing ducts entity names and descriptions
ent-PlumbingDuctBase = fluid duct
    .desc = A duct for transporting reagents through the plumbing network.

ent-PlumbingDuctStraight = fluid duct
    .suffix = Straight
    .desc = A straight section of plumbing duct for transporting reagents.

ent-PlumbingDuctBend = fluid duct
    .suffix = Bend
    .desc = A bend section of plumbing duct for changing the direction of reagent flow.

ent-PlumbingDuctTJunction = fluid duct
    .suffix = T-Junction
    .desc = A T-junction section of plumbing duct for splitting reagent flow.

ent-PlumbingDuctFourway = fluid duct
    .suffix = Fourway
    .desc = A fourway section of plumbing duct for complex reagent flow routing.

ent-PlumbingDuctManifold = fluid manifold
    .desc = A manifold for connecting ducts on all layers.

ent-PlumbingDuctStraightAlt1 = fluid duct
    .suffix = Straight Alt 1
    .desc = A straight section of plumbing duct for transporting reagents.

ent-PlumbingDuctStraightAlt2 = fluid duct
    .suffix = Straight Alt 2
    .desc = A straight section of plumbing duct for transporting reagents.

ent-PlumbingDuctBendAlt1 = fluid duct
    .suffix = Bend Alt 1
    .desc = A bend section of plumbing duct for changing the direction of reagent flow.

ent-PlumbingDuctBendAlt2 = fluid duct
    .suffix = Bend Alt 2
    .desc = A bend section of plumbing duct for changing the direction of reagent flow.

ent-PlumbingDuctTJunctionAlt1 = fluid duct
    .suffix = T-Junction Alt 1
    .desc = A T-junction section of plumbing duct for splitting reagent flow.

ent-PlumbingDuctTJunctionAlt2 = fluid duct
    .suffix = T-Junction Alt 2
    .desc = A T-junction section of plumbing duct for splitting reagent flow.

ent-PlumbingDuctFourwayAlt1 = fluid duct
    .suffix = Fourway Alt 1
    .desc = A fourway section of plumbing duct for complex reagent flow routing.

ent-PlumbingDuctFourwayAlt2 = fluid duct
    .suffix = Fourway Alt 2
    .desc = A fourway section of plumbing duct for complex reagent flow routing.

ent-PlumbingDuctManifoldAlt1 = fluid manifold
    .suffix = Alt 1
    .desc = A manifold for connecting ducts on all layers.

ent-PlumbingDuctManifoldAlt2 = fluid manifold
    .suffix = Alt 2
    .desc = A manifold for connecting ducts on all layers.

# RPLD tools entity names and descriptions
ent-RPLD = RPLD
    .desc = A device used to rapidly deploy plumbing ducts and machines.

ent-RPLDEmpty = empty RPLD
    .suffix = Empty
    .desc = An empty Rapid Plumbing Device that needs to be recharged.

ent-RPLDRecharging = experimental RPLD
    .suffix = AutoRecharge
    .desc = Cyborg-mounted Rapid Plumbing Device which creates compressed matter on the fly using an internal fabricator.

ent-RPLDExperimental = experimental RPLD
    .suffix = Admeme
    .desc = A bluespace-enhanced rapid plumbing device that passively generates its own compressed matter.

# Patch entities
ent-BasePatch = patch
    .desc = On-touch administration of chemicals.

ent-Patch = patch
    .desc = On-touch administration of chemicals.
