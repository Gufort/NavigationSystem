using System;
using System.Collections.Generic;

namespace Navigation
{
    public static class NavigationRules
    {
        private static Condition Is(Variable input, string name)
        {
            var term = input.Get(name);
            return new Condition(input.Name + "." + name, () => term.Degree);
        }

        private static Condition Rising(string name, Func<float> value, float start, float full) =>
            new(name, () => Math.Clamp((value() - start) / (full - start), 0, 1));

        private static Condition Was(Fact fact) =>
            Rising("Previous." + fact.Name, () => fact.Previous, .25f, .75f);

        public static Rule[] Create(FuzzyController car)
        {
            var rules = new List<Rule>();
            // Сначала промежуточные заключения, затем правила управления.
            // Один и тот же факт может подтверждаться несколькими правилами.
            Condition Infer(string id, string description, Condition when, Fact result = null)
            {
                result ??= new Fact(id);
                rules.Add(new Rule(id, description, when, 1, result));
                return new Condition(result.Name, () => result.Degree);
            }

            var close = Is(car.Front, "Near");
            var ahead = Is(car.Front, "Medium");
            var clear = Is(car.Front, "Far");
            var centerClose = Is(car.Center, "Near");
            var pathForward = Rising("BodyPath.Forward", () => car.PathForward, .25f, .9f);
            var pathLeft = Rising("BodyPath.Left", () => car.PathLeft, .25f, .9f);
            var pathRight = Rising("BodyPath.Right", () => car.PathRight, .25f, .9f);
            var noPath = !(pathForward | pathLeft | pathRight);
            var left = Is(car.Left, "Near");
            var right = Is(car.Right, "Near");
            var near = Is(car.Goal, "Near");
            var far = Is(car.Goal, "Far");
            var arrived = Infer("park", "Удерживать остановку в зоне цели",
                !Rising("Closest.Outside", () => car.Closest / car.ArrivalDistance, 1, 1.02f), car.Parked);
            var stop = arrived | Is(car.Goal, "Arrived");

            var stalled = Rising("Stationary.Long", () => car.StationaryTime / car.StuckSeconds, .9f, 1);
            var stuckWithoutPath = stalled & noPath;
            var looping = Rising("NoProgress.Long", () => car.NoProgress, 5, 6);
            var approaching = Rising("Drive.Forward", () => car.Result.Drive, 0, .1f);
            var blocked = Infer("blocked", "Мало места впереди, сзади есть запас",
                !Rising("Center.Space", () => car.Center.Value, .93f, 1.03f) &
                Rising("Rear.Space", () => car.Rear.Value, 1.1f, 1.2f) &
                Rising("Goal.Outside", () => car.Goal.Value, .9f, 1.1f) & approaching & noPath);
            // Боковая стена в заднем секторе может закрывать только одну дугу.
            var reverseLeft = Rising("Reverse.Left", () => car.ReverseLeft, .03f, .12f);
            var reverseRight = Rising("Reverse.Right", () => car.ReverseRight, .03f, .12f);
            var reversePath = reverseLeft | reverseRight;
            var behind = Is(car.Rear, "Near") & !reversePath;
            var corner = noPath & !Rising("Side.Clearance", () => Math.Min(car.Left.Value, car.Right.Value), .9f, 1.1f);
            var tight = noPath & !Rising("RearAxis.Room", () => car.RearAxis, 1.05f, 1.2f);
            var shortReverse = tight & reversePath & Rising("RearAxis.Margin", () => car.RearAxis, .85f, .92f);
            var rearFree = (Rising("RearAxis.Free", () => car.RearAxis, .95f, 1.05f) | shortReverse) &
                !Rising("Rear.Blocked", behind.Evaluate, .35f, .5f);
            var wasBacking = Was(car.Reverse);
            var timeLeft = !Rising("Reverse.Expired", () => car.ReverseTime / car.ReverseSeconds, .95f, 1);
            var pinned = !Rising("Nose.Clearance", () => car.NoseClearance, .055f, .14f);
            var goalLeft = Rising("Angle.Positive", () => car.Angle.Value, -1, 0);
            var clearBearing = Rising("Goal.Path", () =>
                car.GoalClearance - Math.Min(car.Range, car.Goal.Value), -.2f, 0);
            var realign = Infer("realign", "Оставить место для поворота к близкой цели",
                clearBearing & !Rising("Goal.TurnSpace", () => car.Goal.Value, 1.45f, 1.85f) &
                Rising("Goal.ToSide", () => Math.Abs(car.Angle.Value), 46, 56) & reversePath);
            var needRoom = Rising("Realign.Strong", realign.Evaluate, .49f, .51f);
            var squeeze = tight & !Rising("Nose.TurnRoom", () => car.NoseClearance, .135f, .15f);
            var rearGoal = Infer("rear-goal", "Проехать к близкой цели через свободный задний проход",
                !Rising("Goal.ReverseRange", () => car.Goal.Value, 3.5f, 4f) &
                Rising("Goal.Astern", () => Math.Abs(car.Angle.Value), 148, 160) &
                Rising("RearAxis.Passage", () => car.RearAxis, 1.5f, 2.2f) & reversePath);
            var reverse = Infer("back-out", "Отойти при нехватке места для манёвра",
                !stop & rearFree & !wasBacking & (rearGoal | squeeze | needRoom | pinned | stuckWithoutPath | blocked), car.Reverse);
            Infer("keep-backing", "Продолжать отход, пока сзади свободно",
                !stop & rearFree & wasBacking & (rearGoal | timeLeft | (corner & reversePath)), car.Reverse);

            var courseFree = Rising("Center.Margin", () =>
                car.Center.Value - Math.Min(car.Goal.Value, car.Range * .7f), -.1f, .1f);
            var closer = Rising("Progress.Positive", () => car.Progress, .1f, .2f);
            var visible = Rising("Goal.Visible", () => car.Center.Value - car.Goal.Value, 0, .15f);
            var facing = !Rising("Angle.Wide", () => Math.Abs(car.Angle.Value), 30, 40);
            var exitPath = (goalLeft & pathLeft) | (!goalLeft & pathRight);
            var nearby = !Rising("Goal.Distant", () => car.Goal.Value / car.Range, 1.6f, 1.8f);
            // За пределами дальномеров свободные первые метры ещё не означают,
            // что вход открыт. Проверяем всю полосу до цели, включая её края.
            var sight = Rising("Goal.Unobstructed", () => car.GoalClearance - car.Goal.Value, -.05f, 0);
            var wideTurn = sight & exitPath &
                !Rising("Goal.Behind", () => Math.Abs(car.Angle.Value), 150, 165);
            var direct = Infer("direct", "Свободный выход к цели с учётом ширины кузова",
                clearBearing & (sight | nearby | closer | !Was(car.Wall)) &
                (wideTurn | (!Rising("Goal.Turn", () => Math.Abs(car.Angle.Value), 90, 110) &
                    (exitPath | facing))) & pathForward & !reverse);
            var resume = Infer("resume", "Свободный курс с продвижением к цели",
                direct | (facing & courseFree & (closer | visible)));
            var wall = Infer("escape", "Перейти к обходу при потере прогресса",
                !stop & (reverse | stuckWithoutPath | blocked | (looping & !resume)), car.Wall);
            Infer("keep-wall", "Не терять стену на внешнем углу",
                !stop & Was(car.Wall) & !resume, car.Wall);

            var room = Rising("Sides.Wide", () => Math.Min(car.Left.Value, car.Right.Value), 1.15f, 1.35f);
            var offAxis = Rising("Angle.Offset", () => Math.Abs(car.Angle.Value), 2, 4);
            var pathTurnLeft = !pathForward & pathLeft & (goalLeft | !pathRight);
            var pathTurnRight = !pathForward & pathRight & (!goalLeft | !pathLeft);
            var moreLeft = Rising("Left.Wider", () => car.Left.Value - car.Right.Value, -.08f, .08f);
            var bothWalls = !Rising("Corridor.BothWalls", () =>
                Math.Max(car.Left.Value, car.Right.Value), .8f, 1.05f);
            var bothSidesOpen = Rising("Corridor.BothSidesOpen", () =>
                Math.Min(car.Left.Value, car.Right.Value), 1.05f, 1.25f);
            var leftOpen = Rising("Corridor.LeftOpen", () => car.Left.Value, .9f, 1.05f);
            var rightOpen = Rising("Corridor.RightOpen", () => car.Right.Value, .9f, 1.05f);
            var exitLeft = leftOpen & right & goalLeft;
            var exitRight = rightOpen & left & !goalLeft;
            // При равном зазоре ориентируемся на цель. В точной симметрии
            // оставляем приоритет слева, иначе противоположные рули гасят друг друга.
            var equalSpace = !Rising("Sides.Different", () => Math.Abs(car.Left.Value - car.Right.Value), .03f, .12f);
            var obstructed = Rising("Goal.Measured", () => car.GoalClearance, -1, 0) &
                Rising("Goal.Obstructed", () => Math.Min(car.Goal.Value, car.Range) - car.GoalClearance, .1f, .4f);
            var inFront = !Rising("Goal.Sideways", () => Math.Abs(car.Angle.Value), 48, 65);
            var intercept = Infer("intercept", "Заранее начать объезд стены на пути к цели",
                obstructed & !Rising("Center.Distant", () => car.Center.Value, 2.5f, 2.95f) &
                inFront & far);
            var tightLeft = !Rising("Left.TurnRoom", () => car.Left.Value, 1.65f, 2.15f);
            var tightRight = !Rising("Right.TurnRoom", () => car.Right.Value, 1.65f, 2.15f);
            var preferGoal = ((room & offAxis) | equalSpace) &
                !(intercept & ((tightLeft & !tightRight) | (tightRight & !tightLeft)));
            var preferLeft = Infer("prefer-left", "При свободных сторонах учитывать направление цели",
                (preferGoal & goalLeft) | (!preferGoal & moreLeft));
            var previousLeft = Was(car.BypassLeft);
            var previousRight = Was(car.BypassRight);
            var remember = previousLeft | previousRight;
            // При касательном подходе к стене центральный луч ещё длинный.
            // Ближние лучи 30° и 60° уточняют, с какой стороны зажат нос.
            var grazing = Rising("Center.Long", () => car.Center.Value, 1.4f, 1.75f) & !pathForward;
            var peelRight = grazing & rightOpen & !Rising("Left.Corner", () =>
                Math.Max(car.Distances[6], car.Distances[7]), .92f, 1.12f);
            var peelLeft = grazing & leftOpen & !Rising("Right.Corner", () =>
                Math.Max(car.Distances[4], car.Distances[3]), .92f, 1.12f);
            var obstacle = Rising("Front.Obstacle", () => 1 - clear.Evaluate(), 0, .12f);
            // Смена стороны требует запаса на дугу поворота. У самой стены
            // цель за препятствием уже не должна перетягивать руль обратно.
            var towardGoal = obstructed & far & pathForward &
                Rising("Goal.Lead", () => car.GoalClearance, 1.55f, 1.95f) &
                Rising("Goal.TurnNow", () => Math.Abs(car.Angle.Value), 16, 25) & inFront;
            // Если обе дуги свободны и равноценны, ориентируемся на цель.
            var equalPaths = intercept & pathLeft & pathRight &
                Rising("Goal.RoomToSwitch", () => car.GoalClearance, 1.3f, 1.5f) &
                !Rising("Path.Difference", () => Math.Abs(car.PathLeft - car.PathRight), .04f, .12f) &
                Rising("Goal.Side", () => Math.Abs(car.Angle.Value), 10, 16);
            var openLeft = goalLeft & pathLeft & ((intercept & !pathRight) | towardGoal | equalPaths);
            var openRight = !goalLeft & pathRight & ((intercept & !pathLeft) | towardGoal | equalPaths);
            var forceLeft = peelLeft | openLeft;
            var forceRight = peelRight | openRight;
            var early = intercept | openLeft | openRight;
            var bypass = (wall | obstacle | early) & !stop & !direct;
            var passLeft = Infer("choose-left", "Выбрать или сохранить левый объезд",
                bypass & (forceLeft | (!forceRight & (previousLeft | (!remember & preferLeft)))), car.BypassLeft);
            var passRight = Infer("choose-right", "Выбрать или сохранить правый объезд",
                bypass & (forceRight | (!forceLeft & (previousRight | (!remember & !preferLeft)))), car.BypassRight);

            // Для каждого сектора проверяем дальность обоих лучей и угол до цели.
            var inView = !Rising("Angle.Behind", () => Math.Abs(car.Angle.Value), 100, 110);
            var leftSpace = Rising("Left.Space", () => car.Left.Value, .8f, .9f);
            var rightSpace = Rising("Right.Space", () => car.Right.Value, .8f, .9f);
            var space = (leftSpace & rightSpace) | (goalLeft & leftSpace) | (!goalLeft & rightSpace);
            var scan = Infer("scan", "Искать проход со стороны цели",
                nearby & inView & space & (wall | obstacle));
            var gap = new Condition("Gap", () => car.Gap.Degree);
            var sectors = new Condition[8];
            for (int i = 0; i < sectors.Length; i++)
            {
                int index = i + 1;
                int bearing = 30 * i - 105;
                var reaches = Rising("Rays.Clear", () =>
                    Math.Min(car.Distances[index], car.Distances[index + 1]) - Math.Min(car.Range, car.Goal.Value), -.12f, 0);
                var toward = !Rising("Sector.OffAxis", () => Math.Abs(car.Angle.Value - bearing), 22, 28);
                var sector = new Fact($"Opening {bearing}°");
                rules.Add(new Rule($"gap-{i}", $"Проём в секторе {bearing}°", scan & reaches & toward, 1, sector, car.Gap));
                sectors[i] = new Condition(sector.Name, () => sector.Degree);
            }

            var slow = car.Drive.Get("Drive.Slow");
            var medium = car.Drive.Get("Drive.Medium");
            var fast = car.Drive.Get("Drive.Fast");
            var back = car.Drive.Get("Drive.Reverse");
            var neutral = car.Drive.Get("Drive.Neutral");
            var straight = car.Steering.Get("Steering.Straight");
            var turnLeft = car.Steering.Get("Steering.Left");
            var turnRight = car.Steering.Get("Steering.Right");
            var hardLeft = car.Steering.Get("Steering.SharpLeft");
            var hardRight = car.Steering.Get("Steering.SharpRight");
            var none = car.Brake.Get("Brake.None");
            var soft = car.Brake.Get("Brake.Soft");
            var hard = car.Brake.Get("Brake.Hard");

            var forward = !reverse & !stop;
            var cruise = forward & (clear | pathForward) & !wall & !gap;
            var corridor = cruise & bothWalls;
            // В коридоре не тянемся к цели сквозь боковую стену.
            // Возобновляем целевое руление, когда открылась сторона цели.
            var seek = (forward & direct) | (!early & cruise &
                ((pathForward & bothSidesOpen) | ((exitLeft | exitRight) & exitPath)));
            var follow = forward & wall & !gap;
            var avoid = forward & !wall & !gap & (((ahead | close) & noPath) | early);
            var bend = Is(car.Angle, "SharpLeft") | Is(car.Angle, "SharpRight");
            var gapLeft = sectors[4] | sectors[5] | sectors[6] | sectors[7];
            var gapRight = sectors[0] | sectors[1] | sectors[2] | sectors[3];
            // На заднем ходу нос поворачивается в сторону, противоположную рулю.
            var steerBackLeft = reverseLeft & (!reverseRight | (right & !left & !peelLeft & !tight));
            var steerBackRight = reverseRight & (!reverseLeft | (left & !right & !peelRight & !tight));
            var aimBack = clearBearing & near;
            var backLeft = steerBackRight | (!steerBackLeft & ((aimBack & goalLeft) |
                (!aimBack & ((gap & gapLeft) | (!gap & passLeft)))));
            var backRight = steerBackLeft | (!steerBackRight & ((aimBack & !goalLeft) |
                (!aimBack & ((gap & gapRight) | (!gap & passRight)))));
            rules.AddRange(new Rule[]
            {
                new("stop", "Цель достигнута", stop, 1, neutral, straight, hard),
                new("approach", "Плавный подъезд к цели", forward & near & !close, 1, slow, soft),
                new("danger", "Корпус не проходит вперёд и по сторонам", forward & centerClose & noPath, 1, neutral, hard),
                new("caution", "Замедлиться перед препятствием", forward & ahead, 1, slow, soft),
                new("gap", "Пройти через проём к цели", forward & gap & clear & far, 1, medium, none),
                new("open", "Свободный путь", cruise & far & !bend & !corridor & !early, 1, fast, none),
                new("early-turn", "Снизить скорость перед объездом", forward & early, 1, medium, soft),
                new("bend", "Замедлиться на повороте", cruise & far & bend & !corridor, 1, medium, none),
                new("corridor-drive", "Медленно двигаться внутри коридора", corridor & far, 1, medium, none),
                new("left-wall", "Отойти от левой стены",
                    cruise & left & rightOpen, 1, turnRight),
                new("right-wall", "Отойти от правой стены",
                    cruise & right & leftOpen, 1, turnLeft),
                new("pass-left", "Объезд слева", avoid & passLeft, 1, hardLeft),
                new("pass-right", "Объезд справа", avoid & passRight, 1, hardRight),
                new("rear-stop", "Сзади препятствие", reverse & behind, 1, neutral, straight, hard),
                new("rear-slow", "Замедлиться при отходе", reverse & Is(car.Rear, "Medium"), 1, soft),
                new("back-left", "Отъехать, разворачивая нос влево", reverse & !rearGoal & !behind & backLeft, 1, back, hardRight, none),
                new("back-right", "Отъехать, разворачивая нос вправо", reverse & !rearGoal & !behind & backRight, 1, back, hardLeft, none),
                new("trace", "Двигаться вдоль стены", follow & clear & far, 1, medium, none)
            });

            var parking = reverse & rearGoal;
            float RearError() => Math.Min(1.7f, car.Distances[10]) - Math.Min(1.7f, car.Distances[0]);
            var rearLeft = Rising("Rear.Left", RearError, .03f, .3f);
            var rearRight = Rising("Rear.Right", () => -RearError(), .03f, .3f);
            rules.Add(new Rule("reverse-drive", "Подъехать к цели задним ходом", parking, 1, back, soft));
            rules.Add(new Rule("reverse-center", "Держать заднюю ось по центру прохода", parking & !rearLeft & !rearRight, 1, straight));
            rules.Add(new Rule("reverse-left", "Сместить корму влево", parking & rearLeft, 1, hardLeft));
            rules.Add(new Rule("reverse-right", "Сместить корму вправо", parking & rearRight, 1, hardRight));

            void Steer(string id, Condition when, Variable angle)
            {
                rules.Add(new Rule(id + "-straight", "Держать курс", when & Is(angle, "Aligned"), 1, straight));
                rules.Add(new Rule(id + "-left", "Курс влево", when & Is(angle, "Left"), 1, turnLeft));
                rules.Add(new Rule(id + "-right", "Курс вправо", when & Is(angle, "Right"), 1, turnRight));
                rules.Add(new Rule(id + "-sharp-left", "Круто влево", when & Is(angle, "SharpLeft"), 1, hardLeft));
                rules.Add(new Rule(id + "-sharp-right", "Круто вправо", when & Is(angle, "SharpRight"), 1, hardRight));
            }

            Steer("goal", seek, car.Angle);
            rules.Add(new Rule("body-path-left", "Проверенная траектория влево свободна",
                forward & pathTurnLeft & !peelLeft & !avoid, 1, medium, turnLeft, soft));
            rules.Add(new Rule("body-path-right", "Проверенная траектория вправо свободна",
                forward & pathTurnRight & !peelRight & !avoid, 1, medium, turnRight, soft));
            rules.Add(new Rule("peel-left", "Отвести нос от правой стены", forward & peelLeft, 1, slow, hardLeft, soft));
            rules.Add(new Rule("peel-right", "Отвести нос от левой стены", forward & peelRight, 1, slow, hardRight, soft));
            rules.Add(new Rule("body-path-forward", "Кузов проходит прямо",
                forward & pathForward & (ahead | close), 1, slow, soft));
            // Разница боковых дальностей показывает, к какой стене машина ближе.
            // Поворот включается только при заметном смещении; иначе держим прямой руль.
            var centerLeft = Rising("Corridor.CenterLeft", () => car.Left.Value - car.Right.Value, .06f, .28f);
            var centerRight = Rising("Corridor.CenterRight", () => car.Right.Value - car.Left.Value, .06f, .28f);
            var centered = !Rising("Corridor.OffCenter", () =>
                Math.Abs(car.Left.Value - car.Right.Value), .04f, .12f);
            rules.Add(new Rule("corridor-center-left", "Сместиться к центру прохода влево",
                corridor & centerLeft, 1, turnLeft));
            rules.Add(new Rule("corridor-center-right", "Сместиться к центру прохода вправо",
                corridor & centerRight, 1, turnRight));
            rules.Add(new Rule("corridor-center-hold", "Держать центр прохода",
                corridor & centered, 1, straight));
            var inside = !Rising("Goal.BeyondRange", () => car.Goal.Value / car.Range, .95f, 1.05f);
            Steer("approach", forward & gap & inside, car.ApproachAngle);
            var enter = forward & !inside;
            rules.Add(new Rule("enter-left", "Войти в проём слева", enter & sectors[4], 1, turnLeft));
            rules.Add(new Rule("enter-right", "Войти в проём справа", enter & sectors[3], 1, turnRight));
            rules.Add(new Rule("enter-hard-left", "Повернуть в левый проход",
                enter & (sectors[5] | sectors[6] | sectors[7]), 1, hardLeft));
            rules.Add(new Rule("enter-hard-right", "Повернуть в правый проход",
                enter & (sectors[0] | sectors[1] | sectors[2]), 1, hardRight));

            var centerClear = Is(car.Center, "Far");
            rules.Add(new Rule("corner-left", "Препятствие по центру, объезд слева", follow & !centerClear & passLeft, 1, hardLeft));
            rules.Add(new Rule("corner-right", "Препятствие по центру, объезд справа", follow & !centerClear & passRight, 1, hardRight));

            // Поперечные зазоры измерены впереди машины по лучам 30° и 60°.
            float offset = .36f * car.Range;
            float scale = .12f * car.Range;
            void Trace(string id, Condition side, Func<float> error)
            {
                var tracking = follow & centerClear & side;
                var toLeft = Rising(id + ".Left", error, 0, .25f * scale);
                var toRight = Rising(id + ".Right", () => -error(), 0, .25f * scale);
                var sharp = Rising(id + ".Sharp", () => Math.Abs(error()), .42f * scale, 1.6f * scale);
                rules.Add(new Rule(id + "-hold", "Сохранять зазор", tracking & !(toLeft | toRight), 1, straight));
                rules.Add(new Rule(id + "-left", "Поправка влево", tracking & toLeft & !sharp, 1, turnLeft));
                rules.Add(new Rule(id + "-right", "Поправка вправо", tracking & toRight & !sharp, 1, turnRight));
                rules.Add(new Rule(id + "-hard-left", "Обогнуть угол влево", tracking & toLeft & sharp, 1, hardLeft));
                rules.Add(new Rule(id + "-hard-right", "Обогнуть угол вправо", tracking & toRight & sharp, 1, hardRight));
            }
            Trace("right-edge", passLeft, () => Math.Min(offset, car.LeftGap) - car.RightGap);
            Trace("left-edge", passRight, () => car.LeftGap - Math.Min(offset, car.RightGap));
            return rules.ToArray();
        }
    }
}
