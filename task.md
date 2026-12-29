<!-- The notes within these arrows are for you but can be deleted. -->



\## Summary



Fluent will allow us to properly apply grammar rules, which we would otherwise need to code in C# every time. We might be able to handle the grammar in the English language, but other languages with more complex rules for word forms would have a hard time. We can also use Fluent to store status texts and perform fancy formatting.



\## Examples



en-US.ftl

```

coins =

&#x20;   { $count ->

&#x20;       \[one] { $count } coin

&#x20;      \*\[other] { $count } coins

&#x20;   }

```



C#

```

loc.Get("coins", ("count", 1));

loc.Get("coins", ("count", 5));

```



Output

```

1 coin

5 coins



```



\-------------



en-US.ftl

```

player-joined =

&#x20;   { $gender ->

&#x20;       \[male] He joined the game.

&#x20;       \[female] She joined the game.

&#x20;      \*\[other] They joined the game.

&#x20;   }

```



C# Usage

`loc.Get("player-joined", ("gender", "female"));`



Output

`She joined the game.`



\-------------



en-US.ftl

```

quest-status =

&#x20;   { $completed ->

&#x20;       \[true] Quest Completed!

&#x20;      \*\[false] Quest In Progress...

&#x20;   }

```



C# Usage

`loc.Get("quest-status", ("completed", true));`



Output

`Quest Completed!`



\-------------



en-US.ftl

```

start-button =

&#x20;   .label = Start Game

&#x20;   .tooltip = Begin a new adventure

```



C# Usage

```

var message = bundle.GetMessage("start-button");

var tooltip = bundle.FormatPattern(message.Attributes\["tooltip"]);

```



Output

`Begin a new adventure`



\-------------



en-US.ftl

`score = Score: { NUMBER($points) }`



C#

`loc.Get("score", ("points", 12345));`





Output

`Score: 12,345`



\## Links

https://firefox-source-docs.mozilla.org/l10n/fluent/index.html

https://docs.spacestation14.com/en/ss14-by-example/fluent-and-localization.html





