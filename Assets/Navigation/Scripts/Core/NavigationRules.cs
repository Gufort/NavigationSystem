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
            var behind = Is(car.Rear, "Near");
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
            var rearFree = Rising("RearAxis.Free", () => car.RearAxis, .95f, 1.05f) &
                !Rising("Rear.Blocked", behind.Evaluate, .35f, .5f);
            var wasBacking = Was(car.Reverse);
            var timeLeft = !Rising("Reverse.Expired", () => car.ReverseTime / car.ReverseSeconds, .95f, 1);
            var reverse = Infer("back-out", "Начать отход при застревании",
                !stop & rearFree & !wasBacking & (stuckWithoutPath | blocked), car.Reverse);
            Infer("keep-backing", "Продолжать отход, пока сзади свободно",
                !stop & rearFree & wasBacking & timeLeft, car.Reverse);

            var courseFree = Rising("Center.Margin", () =>
                car.Center.Value - Math.Min(car.Goal.Value, car.Range * .7f), -.1f, .1f);
            var closer = Rising("Progress.Positive", () => car.Progress, .1f, .2f);
            var visible = Rising("Goal.Visible", () => car.Center.Value - car.Goal.Value, 0, .15f);
            var facing = !Rising("Angle.Wide", () => Math.Abs(car.Angle.Value), 30, 40);
            var resume = Infer("resume", "Свободный курс с продвижением к цели",
                facing & courseFree & (closer | visible));
            var wall = Infer("escape", "Перейти к обходу при потере прогресса",
                !stop & (reverse | stuckWithoutPath | blocked | (looping & !resume)), car.Wall);
            Infer("keep-wall", "Не терять стену на внешнем углу",
                !stop & Was(car.Wall) & !resume, car.Wall);

            var room = Rising("Sides.Wide", () => Math.Min(car.Left.Value, car.Right.Value), 1.15f, 1.35f);
            var offAxis = Rising("Angle.Offset", () => Math.Abs(car.Angle.Value), 2, 4);
            var goalLeft = Rising("Angle.Positive", () => car.Angle.Value, -1, 0);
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
            var preferGoal = (room & offAxis) | equalSpace;
            var preferLeft = Infer("prefer-left", "При свободных сторонах учитывать направление цели",
                (preferGoal & goalLeft) | (!preferGoal & moreLeft));
            var previousLeft = Was(car.BypassLeft);
            var previousRight = Was(car.BypassRight);
            var remember = previousLeft | previousRight;
            var obstacle = Rising("Front.Obstacle", () => 1 - clear.Evaluate(), 0, .12f);
            var bypass = (wall | obstacle) & !stop;
            var passLeft = Infer("choose-left", "Выбрать или сохранить левый объезд",
                bypass & (previousLeft | (!remember & preferLeft)), car.BypassLeft);
            var passRight = Infer("choose-right", "Выбрать или сохранить правый объезд",
                bypass & (previousRight | (!remember & !preferLeft)), car.BypassRight);

            // Для каждого сектора проверяем дальность обоих лучей и угол до цели.
            var nearby = !Rising("Goal.Distant", () => car.Goal.Value / car.Range, 1.6f, 1.8f);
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
            var exitPath = (goalLeft & pathLeft) | (!goalLeft & pathRight);
            var seek = (cruise & pathForward & bothSidesOpen) |
                (cruise & (exitLeft | exitRight) & exitPath);
            var follow = forward & wall & !gap;
            var avoid = forward & !wall & !gap & (ahead | close) & noPath;
            var bend = Is(car.Angle, "SharpLeft") | Is(car.Angle, "SharpRight");
            var gapLeft = sectors[4] | sectors[5] | sectors[6] | sectors[7];
            var gapRight = sectors[0] | sectors[1] | sectors[2] | sectors[3];
            var backLeft = (gap & gapLeft) | (!gap & passLeft);
            var backRight = (gap & gapRight) | (!gap & passRight);
            rules.AddRange(new Rule[]
            {
                new("stop", "Цель достигнута", stop, 1, neutral, straight, hard),
                new("approach", "Плавный подъезд к цели", forward & near & !close, 1, slow, soft),
                new("danger", "Корпус не проходит вперёд и по сторонам", forward & centerClose & noPath, 1, neutral, hard),
                new("caution", "Замедлиться перед препятствием", forward & ahead, 1, slow, soft),
                new("gap", "Пройти через проём к цели", forward & gap & clear & far, 1, medium, none),
                new("open", "Свободный путь", cruise & far & !bend & !corridor, 1, fast, none),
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
                new("back-left", "Отъехать, разворачивая нос влево", reverse & !behind & backLeft, 1, back, hardRight, none),
                new("back-right", "Отъехать, разворачивая нос вправо", reverse & !behind & backRight, 1, back, hardLeft, none),
                new("trace", "Двигаться вдоль стены", follow & clear & far, 1, medium, none)
            });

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
                forward & pathTurnLeft, 1, medium, turnLeft, soft));
            rules.Add(new Rule("body-path-right", "Проверенная траектория вправо свободна",
                forward & pathTurnRight, 1, medium, turnRight, soft));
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
