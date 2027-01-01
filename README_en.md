# RimWarehub

[繁體中文](README.md) | **English**

![RimWarehub](About/Preview.png)

A storage expansion built on the game's own mechanics. For RimWorld 1.7, requires [Harmony](https://github.com/pardeike/HarmonyRimWorld).

- Cabinets hold several stacks per tile. Stored items are hidden from the map, take no damage and do not deteriorate.
- One controller is one network. View and tidy every linked cabinet at once.
- Items hauled into a wall terminal are sorted into the cabinets. Pawns also fetch work materials from the terminal when it is closer.
- With the controller in range of an orbital trade beacon, everything in the network can be traded.

## Screenshots

The cabinets, with the warehouse controller at the lower left and terminals on the walls:

![Cabinets](docs/images/overview.jpg)

Selecting the controller draws a line to every linked device:

![Controller links](docs/images/network.jpg)

The terminal window lists everything in the network:

![Terminal window](docs/images/terminal_en.jpg)

## Installation

1. Subscribe to or download Harmony.
2. Download this repository (green Code button, then Download ZIP). Extract it, rename the folder to `RimWarehub` and put it in `RimWorld\Mods`. You should see `About` directly inside the folder.
3. Enable it in the mod list, below Harmony.

The DLL is included. You do not need to compile anything.

## Buildings

| Building | Capacity | Stores | Research |
| --- | --- | --- | --- |
| Storage cabinet | 8 stacks | Raw materials, manufactured goods, medicine and other general items | Complex furniture |
| Large storage cabinet (2x1) | 16 stacks | Same | Complex furniture |
| Armory cabinet | 20 items | Weapons | Complex furniture |
| Wardrobe cabinet | 20 items | Apparel | Complex furniture |
| Armor cabinet | 20 items | High-tech armor and helmets. Higher default priority than the wardrobe | Complex furniture |
| Misc cabinet | 20 items | Minified furniture, books and chunks (chunks must be allowed first) | Complex furniture |
| Fridge cabinet | 8 stacks | Food and perishables. 120 W, cools only its inside, -2°C by default. Corpses can be allowed, up to 500 kg in total | Air conditioning |
| Warehouse controller | | One controller is one network. Needs no power | Smithing |
| Wall terminal | | Where pawns store and fetch items and where you take items out | Smithing |
| Loading cabinet | 8 stacks | Items you choose. Not part of a network, not counted as resources | Complex furniture |

## How to use

1. Build cabinets and a warehouse controller. Select the controller and use "Link all devices", or select cabinets and use "Link to network".
2. Build a terminal against a wall and link it. Items hauled into it are sorted into the cabinets.
3. When the walk through a terminal is shorter than the walk to the cabinet, counting the way around walls, pawns also fetch from it: bill ingredients, meals, medicine, construction materials, fuel, apparel, weapons and carried drugs.
4. Select the terminal and use "Use terminal" to take items out. "Allowed users" limits whether colonists, mechanoids or animals may use it.
5. With the controller in range of a powered orbital trade beacon, everything in the network can be traded.
6. To change the material, place the same kind of cabinet over the old one. The network link and storage settings are kept.

A network works within one map. For networks across maps and digital storage, see the add-on [Applied RimEnergy](https://github.com/nekoyasha2512/RimWarehubAppliedRimEnergy).

## FAQ

**Can I add it to an existing save?** Yes.

**Can I remove it?** Unload loading cabinets first, or the items inside will be lost. Items in storage cabinets stay on the ground. Red errors on the first load after removal are expected and disappear after saving once.

**Does it work with Pick Up And Haul?** Yes. The automated tests include a run with it enabled.

**What if the controller is destroyed?** The items are not affected. Build a new one and link again.

**The armor cabinet refuses armor from another mod.** It accepts shell, middle and headgear apparel of spacer tech or higher with at least 50% sharp armor. Other items can be added with an XML list, see the [API reference](API_en.md).

## Reporting problems

Use [Issues](https://github.com/nekoyasha2512/RimWarehub/issues) and include the game version, mod list, steps to reproduce and the log. The log may contain your Windows user name, so check it before posting.

## For mod authors and developers

- [API_en.md](API_en.md): the public API and XML-only extension points
- [Examples/RimWarehubExample](Examples/RimWarehubExample): an example add-on you can compile
- [DEVELOPMENT_en.md](DEVELOPMENT_en.md): building, testing and code layout
- [CHANGELOG.md](CHANGELOG.md): release notes

## License

Code and textures are under the [MIT License](LICENSE). You may use, modify and redistribute them as long as you keep the author name and license notice.

RimWorld is copyright Ludeon Studios. This is a fan-made mod and is not affiliated with Ludeon Studios.
