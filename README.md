# FHM 13 Save Editor

Edits players, teams, staff and leagues in Franchise Hockey Manager 13 saved games.

![Editing lines](screenshots/lines.png)

**Get it:** download the program from the [latest release](https://github.com/jptrx/fhm13-save-editor/releases/latest) and run it. It needs Windows and the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (x64). The program isn't signed, so Windows may warn you the first time you start it.

This is an unofficial fan project. It isn't made or supported by the developers of Franchise Hockey Manager. Keep a backup of any league you care about.

1. In the game, save your league and go back to the main menu.
2. Pick the league in the editor, choose a row, and change what you want. Edited rows get a dot.
3. Use **Save as new league** to write a copy and leave the original alone, or **Save** to overwrite. Save first puts the original files in `Documents\FHM 13 Editor Backups`.
4. Load the league in the game.

To restore a backup, close the league in the game and copy the backed-up files into the league's folder.

## What can be edited

- **Players:** ratings, potential, positions, player template, name, nickname, birth date, hometown, nationality, languages, family, height, weight, shooting side, jersey and preferred number, reputation, injury proneness, personality, favourite and disliked team, junior preference, special abilities, injuries, suspensions, national team call-ups, retirement
- **Contracts:** years, salary, cap hit, no-trade and no-movement clauses, entry-level contracts, league rights
- **Rosters:** move players between teams, send them to a farm team or call them up, sign free agents, release players with or without a buyout, release or retire a whole team
- **Teams:** names, colours, market size, fan loyalty, media, finances, lines, special teams, captains, tactics, rivals, retired numbers, farm teams, college details
- **Arenas:** name, city, seats, boxes, quality, ice size, average attendance
- **Staff:** name, nickname, birth date, hometown, nationality, where they are based, reputation, job, team, salary, contract length, playing style, favourite tactics, coaching, management and scouting ratings, retirement
- **Leagues:** names, trophy, salary cap and floor, style of play, roster limits, trades and transfers, contracts, points, overtime and shootouts
- **Experimental (off until you turn it on):** drafts, playoffs, schedule settings, conferences and divisions, promotion and relegation, turning a salary cap on or off
- **Offers:** accept, change or decline open trades and transfers, and settle your own contract offers
- **New people:** create players and staff

Your own team is marked with a star and comes first on the Teams tab.

Ratings go from 0 to 40, as in the game's commissioner mode. Position ratings, the pass/shoot tendency and staff ratings stop at 20. **Max skills** sets every skill that matters for the player's position to 40.

## Moving, signing and releasing

Open a player's **Team and contract** page, pick a league and a team, and press the button. The league filter above the player list has a **Free agents** entry.

- A move takes the contract along. A move between a club and its own farm team keeps the player under contract with the club.
- A signing is for one year at the league's lowest usual salary. Change the terms on the same page afterwards.
- The player's number stays the same if it's free on the new team, otherwise it changes to the first free one.
- **Release with buyout** makes the club pay for the rest of the contract by the league's buyout rule. **Release for free** costs nothing.
- **Make interested in (your team)** clears the game's own reasons for turning your team down: being too good for your league, not wanting to leave the current team or go overseas, no-trade lists, and earlier refusals. The page says which one applies.
  - For players who are too good for the league, it lowers the hidden scores the game compares with the league's level. Their skills stay the same. The game works these scores out again as the player develops, so make your offer soon after loading the league.
  - The player can still say no to a bad offer, and under-20s from North America may stay out of reach for weaker leagues in Europe.
  - For staff, it lowers their reputation to a level your league can attract.
- The old team's lines, captaincies and social groups are tidied up when you save.

## League rules

The editor shows roster size, contracts, salary cap and floor, and foreign players against the league's limits, before and after a move. If your changes break a limit, it says so when you save and asks whether to go on.

- Outside the regular season, roster size isn't enforced and the cap is 10% higher, as in the game.
- During the season, each team's own cap is used. It starts from the league's cap and changes with the team's spending, so a team that saved money early can spend more later.

A league's **Roster rules** and **Game rules** pages change the rules themselves.

- The game itself lets you change these only on 1 July, between two seasons. That's the safest time to do it here too.
- Rules that depend on each other are kept in line, as in the game: a bigger active roster also raises the contract limit and the protected list if they would be too low.
- **Trade deadline** and **Transfer deadline** also move in the game's calendar. The date has to be in the season that is on.
- A new salary cap moves every team's own cap by the same amount.
- 99 means no limit for rosters, contracts, ages, foreign players and veterans.

## Experimental features

Turn these on with **Options > Enable experimental features**. They add pages to the leagues that are played.

**Caution: they can break your save if you use them on any other day than 1 July**, when the game changes seasons. Use **Save as new league** and try the copy in the game first. On any other day than 30 June or 1 July the editor asks before it writes over your save.

- **Salary cap in use** (League page) gives a league a cap or takes it away. A new cap starts from what the most expensive team pays, so nobody is over it at first.
- **Drafts:** rounds, ages, which picks can be traded, and whether the order turns around every round. Teams get their own picks in new rounds for the coming years, and lose the picks in rounds that are taken away.
- **Playoffs:** the format, and for each round its name, length and rest days. The list has the game's own formats that the league has enough teams for. The playoffs have to be over by 22 June, or the game would move the whole season. They can't be changed from their first day until 1 July.
- **Schedule:** games per team, games between conferences and divisions, and the first day. These are for the next schedule. The game makes it when it gets past 30 June, so set them before that to have them in the coming season. On 1 July the new schedule is already there, and a change made then is for the season after it.
  - Many leagues have ready-made schedules in the game. Those are used as long as the number of games and the divisions fit, and then only **Games per team** makes a difference.
- **Structure:** names of conferences and divisions, which division a team plays in, and how many teams move between a league and the one under it. In leagues where a qualification series decides who moves, that stays as it is.

Not possible: adding new teams, moving a single team to another league, adding or removing divisions, and changing the games that are already on the calendar.

## Points and finances

**Teams > Finances > Starting points** is the number on the game's finance screen that you spend on the 1 July annual budget (arena, player development, marketing) and on monthly expenses.

To give yourself more points for a new season, play until the new season's points show in the game, save before you allocate them, change the number here, and load the league again. If you change it earlier, the game works it out again and your number is lost.

The money left for hiring staff is the staff budget less staff salaries and **Severance paid**, which is what fired staff have cost this season. Raising the severance leaves you with less.

The same page has the salary, transfer and staff budgets, this season's transfer money, buyouts, and the levels chosen for the budgets, marketing, arena, scouting, morale and promotions. There is no separate free-agent budget in the save: the game takes the salary budget, adds this season's transfers, and subtracts the salaries.

## Lines and tactics

- Picking a player who already has another place in the 5-on-5 lines swaps the two. Special teams can only use players in the 5-on-5 lines.
- **Fill empty places** picks the best players left. **Clear all lines** first to rebuild everything.
- A unit follows the team's tactics unless you tick **Own settings for this unit**.
- The game sets the lines of computer-managed teams again before their games, so line changes only last for teams you manage.

## Offers

The Offers tab lists open trades and transfers in the whole save, and contracts your team has offered. Accepting completes the deal at once, and the money is booked when you save. Offers that include draft picks can be declined here, but have to be accepted in the game.

## Injuries, suspensions and retirement

A player's **Profile** page has all three.

- Choose an injury, then set the day it happened and the days left. **Heal injury** takes it away.
- A suspension is a number of games in the player's current league.
- **Retire player** ends the contract without a buyout. **Bring back as a free agent** undoes a retirement, also one from the game.

## National teams

To keep a player out of national teams, untick **National teams can pick the player** on the player's **Profile** page. **Teams > Details** has buttons that do it for the whole team, and lets them back in. **No call-ups** in the league filter above the player list shows everybody who is kept out.

- The game checks this when it picks the squads, so set it before that. A player who is already in a squad stays there.
- The player isn't asked and there's no news about it: the team is simply picked without them.
- Turn it back on before a contract ends. Some clubs run by the computer may overlook a free agent who has it off.
- Use it for a few players, not for a whole country. The game cancels a World Championship if too few countries can put a team together.

## League rights

In leagues where teams keep the rights to players, such as the NHL and the Canadian junior leagues, the **Team and contract** page shows which team may sign the player. The rights to a player under contract stay with the club.

## Jobs of staff

Open a staff member's page, choose a team, a job, a salary and a length under **Job**, and press **Give this job**. It works for people who already have a job too. A team has one head coach and one general manager, so whoever had the job is let go, and the page says who that is. Managers played by a person can't be changed here.

## Team details and arenas

- When a farm team changes clubs, the players its old club had there go back to that club.
- Some teams share an arena. A change shows for all of them.
- **Release all players** and **Retire all players** include the farm teams' players under contract with the club. To undo it, reopen the league without saving.

## New players and staff

**New player** and **New staff** above the lists ask for a name, nation, hometown, position or job, and birth date. Tick **Same ratings as** to copy the person selected in the list. The person created last can be removed again with **Remove** until you save.

## Family

A player's **Profile** page shows the father, grandfather, brothers, sons and grandsons.

- The game only stores the father. Brothers are players with the same father, and a grandfather is the father's father.
- **Father** and **Grandfather** open a list of the league's retired players, where you can search, remove the tie, or create a father who isn't in the game.
- **Add a brother** gives both players the same father. If neither has one, the editor asks for a name and adds him to the retired players. That's how you make Quinn, Jack and Luke Hughes brothers.
- The game's profile page shows the father and the grandfather, but has no line for brothers.

## Good to know

- Ability and potential are recalculated from the ratings with the game's own formula. Potential can be slightly off.
- The editor only opens the save version it was built for. If a game update changes the format, it refuses to open the league instead of guessing.

## Build

    dotnet publish src/Fhm.Editor -c Release -o dist
    dotnet run --project tests/Fhm.Tests -c Release -- <copy of a .lg folder> <empty work folder>

The save layout is in `src/Fhm.Core/schema.json`. Field names there are offsets in the game's own memory.

## License

MIT, see [LICENSE](LICENSE).
