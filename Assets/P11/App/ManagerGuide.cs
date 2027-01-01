using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

/// <summary>One short explanation per topic, with examples and detail in the handbook.</summary>
internal sealed class ManagerGuide
{
    internal static readonly List<ManagerGuide> All = new();
    internal readonly string Section, Title, Tip, Detail;

    ManagerGuide(string section, string title, string tip, string detail)
    {
        (Section, Title, Tip, Detail) = (section, title, tip, detail);
        All.Add(this);
    }

    internal Button Icon() => GameHelp.Icon(Title, Tip);

    internal static ManagerGuide Preference(string kind) => kind switch
    {
        "mentality" => Mentality,
        "pressing" => Pressing,
        "defensive_line" => Line,
        "width" => Width,
        "tempo" => Tempo,
        "passing" => Passing,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    internal static readonly ManagerGuide Manager = new("First steps", "Your job as manager",
        "You pick the team, set tactics and train players. On the pitch, each player has a decision model that acts as their brain and chooses what to do.",
        "Start in Players. Check condition, then open Tactics to review your formation. Watch a match to see how the team plays together. Try one change at a time.");
    internal static readonly ManagerGuide Club = new("First steps", "Your first club",
        "Your first team starts with 22 players. Your club’s country determines the league your main team enters automatically.",
        "Choose a country and city when you create the club. Check My league for your position once standings are published. Enter cups separately.");

    internal static readonly ManagerGuide Fitness = new("Players and fitness", "Match fitness",
        "Players need at least 10% condition to play or train. Condition recovers with time. Check your eleven before a drill or match.",
        "Rest restores roughly 29 percentage points per day. Endurance can speed up recovery slightly. Keep substitutes fit too. Eleven fit players may still leave a gap if you lack a fit goalkeeper.");
    internal static readonly ManagerGuide Forfeit = new("Players and fitness", "If you can’t field eleven",
        "A short side forfeits a league or cup match 0–3. If both sides fall short, it’s 0–0 with no league points. A friendly is withdrawn instead.",
        "Fitness is checked at kick-off. A friendly withdrawal can cost the fee. Check Matches for the next kick-off before training your starters.");
    internal static readonly ManagerGuide Starters = new("Players and fitness", "Choosing starters",
        "Rest marks players below 10% condition. Compare a starter with a replacement, choose Use in draft, then save in Tactics.",
        "A fit reserve can be a better choice than a tired star. Keep reserves fit, especially if you have another match soon.");
    internal static readonly ManagerGuide Automatic = new("Players and fitness", "Automatic replacements",
        "At kick-off the game tries to fill gaps in your saved lineup and replace tired starters. Save your own choices to control who starts.",
        "For a tired starter it looks for the fittest available player in the same role, then another player of the same type (goalkeeper or outfield). Check the actual lineup when play starts.");
    internal static readonly ManagerGuide Score = new("Players and fitness", "Score and best role",
        "A role gives more weight to some abilities than others. Score rates the player in their best role, which can differ from their current position.",
        "Two players with similar scores may suit different jobs. Compare their individual abilities and condition for the position you need.");
    internal static readonly ManagerGuide Roles = new("Players and fitness", "Comparing roles",
        "Best role is a guide. Compare the abilities the position needs. A fast winger might still be a poor choice to defend your flank.",
        "For a high defensive line, compare speed as well as defensive skills. For a midfielder who links play, look at passing. Check the role on the formation before you save.");
    internal static readonly ManagerGuide Growth = new("Players and fitness", "Ability growth",
        "Farther from the centre means stronger. Matches and drills give experience points (XP) across abilities. Lower condition reduces XP.",
        "Playing time affects XP. XP is distributed randomly across abilities. Higher ratings need more XP to improve, so one drill may leave a score unchanged.");
    internal static readonly ManagerGuide Instructions = new("Players and fitness", "Player instructions",
        "Describe a situation and an action. Saved instructions can guide the player in matches that support them. Clear the text and save to remove them.",
        "Try “When our fullback goes forward, cover the space behind him.” Use up to 200 characters. Avoid conflicting requests and personal details. Instructions are guidance, never guaranteed actions.");

    internal static readonly ManagerGuide Formation = new("Tactics", "Formation and lineup",
        "In 4-3-3, four defenders play behind three midfielders and three forwards. Select a shirt to change a player. Save to apply your draft.",
        "The goalkeeper isn’t counted in the formation name. Check all eleven shirts after a change. Training uses the saved lineup even if a draft is open.");
    internal static readonly ManagerGuide Plan = new("Tactics", "Combining tactics",
        "Treat team settings as preferences. How players use them depends on the decision model. Try one change, then watch the effect.",
        "Try high pressing with a high line to compress space. Watch for passes behind your defenders. Short passing with a slower tempo can help build patiently if teammates stay close.");
    internal static readonly ManagerGuide Mentality = new("Tactics", "Mentality",
        "Defensive asks players to protect the goal. Attacking encourages more forward play and can leave gaps. Balanced sits between them.",
        "When protecting a lead, watch whether your team can still move the ball out of defence.");
    internal static readonly ManagerGuide Pressing = new("Tactics", "Pressing",
        "High pressing asks players to close opponents down early. Low pressing favours holding shape and waiting for them to come closer.",
        "Watch the mini pitch. If one player presses alone, an opponent may have an easy pass into space.");
    internal static readonly ManagerGuide Line = new("Tactics", "Defensive line",
        "A high line pushes defenders up and leaves room behind them. A deep line protects that space but gives opponents more room in front.",
        "If runners keep getting behind the last defender, try dropping the line.");
    internal static readonly ManagerGuide Width = new("Tactics", "Width",
        "Wide play encourages players to spread towards the touchlines. Narrow play brings them closer together in the middle.",
        "Try more width against a crowded centre. Watch whether wide players still have passing options.");
    internal static readonly ManagerGuide Tempo = new("Tactics", "Tempo",
        "A fast tempo encourages quick decisions. A slow tempo gives players time to build an attack.",
        "If passes keep going astray under pressure, try slowing down and offering a nearby passing option.");
    internal static readonly ManagerGuide Passing = new("Tactics", "Passing",
        "Short passing favours nearby teammates. Direct passing aims to move forward sooner. Mixed leaves both options open.",
        "Direct play can exploit space behind defenders. Check whether a forward is available to receive the ball.");

    internal static readonly ManagerGuide Group = new("Training", "Training group",
        "Starters uses fit players from your saved lineup. Without a lineup, up to 11 fit players are selected. Choose 1 to 30 fit players.",
        "Rotate players before a fixture. A player at 15% drops to about 5% after a drill and needs time to recover before playing.");
    internal static readonly ManagerGuide Purpose = new("Training", "Choosing a drill",
        "The purpose sets the objective. Relevant abilities and condition affect success. Choosing a drill doesn’t direct XP to a specific ability.",
        "For a passing drill, compare passing ability and condition. Adding tired players can hurt the group’s chances even if it gives them training time.");
    internal static readonly ManagerGuide Rewards = new("Training", "Drill rewards",
        "Players earn XP even if they miss the target. Meet the objective in time to earn any listed club reward. Each participant spends 10 condition points.",
        "A finished drill may still be settling. Check Training for the result during this sign-in and the ledger for Token payments.");

    internal static readonly ManagerGuide Table = new("Competitions", "Reading the table",
        "A win earns 3 points, a draw 1 and a loss 0. P means played, GF goals scored, GD goal difference and Pts points.",
        "GD is goals scored minus goals conceded. A double forfeit gives neither side points. Ties on points go to higher GD, then higher GF, then earlier entry. Your team is highlighted.");
    internal static readonly ManagerGuide Promotion = new("Competitions", "Promotion and relegation",
        "When the country’s round ends, top teams can move up a level and bottom teams can move down.",
        "Moves are between adjacent levels and depend on the number of eligible manager-run teams. First place alone doesn’t guarantee promotion.");
    internal static readonly ManagerGuide Cups = new("Competitions", "Cup entry",
        "Choose an open cup with places left. Select your team and review the club fee before confirming.",
        "Check the start time and your fixtures. Leave enough recovery time for a fit lineup.");
    internal static readonly ManagerGuide Friendly = new("Competitions", "Friendly invitations",
        "The inviter pays when sending. Accepting is free. The invited club pays on its first confirmation. Both sides must confirm kick-off.",
        "Declining refunds the inviter. A changed kick-off needs fresh confirmation. Confirming again doesn’t charge the same side twice.");
    internal static readonly ManagerGuide Withdraw = new("Competitions", "Withdrawing from a friendly",
        "If you withdraw, you lose what you paid. The other side gets its payment back.",
        "Check the time and squad fitness before confirming. Declining an invitation before accepting has different refund rules.");
    internal static readonly ManagerGuide Bot = new("Competitions", "Playing a bot",
        "Choose the opponent’s average condition and review the fee. After booking, look in Matches for kick-off.",
        "Use a friendly to try a formation before a league game. Your players still spend condition. The bot’s condition setting applies to the opponent.");
    internal static readonly ManagerGuide Watching = new("Competitions", "Watching matches",
        "Open a replay to review a match. To give commands, open your own match live and switch off the delay.",
        "Compare how the team lines up with and without the ball. Use Events to revisit key moments in a replay.");
    internal static readonly ManagerGuide Watch = new("Competitions", "Live games and replays",
        "Search for a team or club and filter by match type. The red dot means a game is live. Choose Mine if available to find your teams.",
        "Live games follow current play. Replays let you revisit a finished match without changing its outcome.");

    internal static readonly ManagerGuide Commands = new("In the stadium", "Live commands",
        "Manage your own side during live play. Mentality buttons send immediately. Review substitutions before confirming.",
        "An accepted command can take time to appear. Watch the pitch and Events before sending it again. Replays and delayed viewing disable commands.");
    internal static readonly ManagerGuide LiveMentality = new("In the stadium", "Changing mentality",
        "Choose Defensive, Balanced or Attacking to send a new preference for this match. The players still decide how to respond.",
        "For future matches, edit and save your team’s settings in Tactics.");
    internal static readonly ManagerGuide Subs = new("In the stadium", "Substitutions",
        "Pick Off from the pitch and On from the bench. Up to five changes per team. A player taken off cannot return.",
        "Only players entered for the match can come on. Up to nine fit substitutes enter in shirt number order. Accepted changes wait for a stoppage.");
    internal static readonly ManagerGuide LiveText = new("In the stadium", "Instructions during play",
        "When available, choose a player and duration. Temporary instructions expire. Permanent saves the text for future matches that support it.",
        "Try “When we lose possession, track their left winger.” Try it for a few minutes, this half or this match. The saved instruction returns when it expires. Permanent changes can remain saved even if the live command fails.");
    internal static readonly ManagerGuide Energy = new("In the stadium", "Stamina and condition",
        "Stamina is short-term energy during play. Condition reflects longer-term fitness and carries over between matches.",
        "Watch for a player who repeatedly runs low on stamina. Check the bench before making a change. A fresh substitute can still have low condition.");
    internal static readonly ManagerGuide Movement = new("In the stadium", "Movement",
        "Speed shows how fast the player is moving now. Sprint and Carry show speed limits without and with the ball.",
        "Compare the current speed with Carry when the player dribbles. A player can move more slowly with the ball.");
    internal static readonly ManagerGuide Perception = new("In the stadium", "Perception",
        "Last call is the player’s latest message. Sees counts visible players. Touches it saw lists ball touches the player observed.",
        "Use this to check whether a teammate or a recent touch was visible. A player’s view can differ from your camera.");
    internal static readonly ManagerGuide Radar = new("In the stadium", "Mini pitch",
        "Turn on the mini pitch in Settings for an overview of both teams and the ball.",
        "Look away from the ball to spot an unmarked winger, gaps between the lines or an isolated striker.");
    internal static readonly ManagerGuide Delay = new("In the stadium", "Delayed viewing",
        "Watching 30 seconds behind disables live commands. Turn the delay off to manage your side in real time.",
        "If you can’t find Commands, check that this is your team, the match is still live and you’re watching without a delay.");
    internal static readonly ManagerGuide Events = new("In the stadium", "Match events",
        "The newest events appear first. In a replay, choose an event with a play icon to jump just before it happened.",
        "Watch the build-up to a goal. Check where possession changed and whether a defender had support.");
    internal static readonly ManagerGuide Stats = new("In the stadium", "Match statistics",
        "Compare both teams’ numbers with the score. More possession alone doesn’t tell you which team created better chances.",
        "Use Events to review key moments. Look for a pattern before changing your tactics.");
    internal static readonly ManagerGuide Monitor = new("In the stadium", "Monitoring",
        "These readings describe device performance and, when available, how player decisions were processed.",
        "An answer can arrive too late to be used. Processing figures are technical diagnostics. Check your ledger for Token transactions.");

    internal static readonly ManagerGuide Balances = new("Tokens and transfers", "Wallet and club balances",
        "Your Wallet and club hold separate balances. Move Tokens transfers funds between them. The ledger shows what changed and why.",
        "Moving Tokens preserves their earned or bought status. Check which balance pays before confirming. Some actions offer to move a shortfall from your Wallet to the club.");
    internal static readonly ManagerGuide Earn = new("Tokens and transfers", "Earning Tokens",
        "Look for drills with a club reward. Meet the objective to earn it. Selling or loaning a player can also bring in Tokens after fees.",
        "League, cup and bot match rewards depend on the result and current rates. Friendlies between two managers pay no match reward. Check the ledger for each change.");
    internal static readonly ManagerGuide Buy = new("Tokens and transfers", "Buying Tokens",
        "A one-time purchase adds Tokens once. A monthly plan repeats until stopped. Bonuses can change as you use the monthly allowance.",
        "Check the final amount, renewal terms and payment method before confirming a purchase.");
    internal static readonly ManagerGuide Market = new("Tokens and transfers", "Sales and loans",
        "A sale is permanent. A loan lasts for the listed days. Your club pays if the seller accepts. A Wallet transfer happens when you send the offer.",
        "Any transferred Tokens stay in the club if the offer is declined. Check the club balance before making another bid.");
    internal static readonly ManagerGuide Sign = new("Tokens and transfers", "Signing a player",
        "Compare today’s players by best role and score. Choose Sign to review the club fee and any Wallet transfer before you confirm.",
        "Check whether the player fills a gap in your formation. A high score in another role may be less useful than a fit replacement in the position you need.");
    internal static readonly ManagerGuide Offers = new("Tokens and transfers", "Tracking offers",
        "Received shows bids on your listings. Sent shows receipts from this sign-in only. A receipt records the status when you sent the offer.",
        "The seller may have replied since. Check your roster and ledger before repeating an offer.");
    internal static readonly ManagerGuide List = new("Tokens and transfers", "Listing a player",
        "Set an asking price for a sale or loan. Review the fee and estimated proceeds before posting. Choose which bid to accept in Offers.",
        "Check how many fit players will remain and whether you need to change your saved lineup.");
    internal static readonly ManagerGuide Fees = new("Tokens and transfers", "Transfer fees",
        "The estimated platform fee is 5% for a sale and 10% for a loan. Compare what your club keeps after the fee.",
        "The accepted bid can differ from the asking price. Check the proceeds on the final confirmation.");
}
