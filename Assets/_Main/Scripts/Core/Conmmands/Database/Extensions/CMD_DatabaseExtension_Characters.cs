using System.Collections;
using System.Collections.Generic;
using System;
using System.Linq;
using UnityEngine;
using CHARACTERS;





using static COMMANDS.CommandLayout;

namespace COMMANDS
{


    public class CMD_DatabaseExtension_Characters : CMD_DatabaseExtension
    {
        private static string[] PARAM_ENABLE => new string[] { "-e", "-enabled" };
        private static string[] PARAM_IMMEDIATE => new string[] { "-i", "-immediate" };
        private static string[] PARAM_SPEED => new string[] { "-spd", "-speed" };
        private static string[] PARAM_SMOOTH => new string[] { "-sm", "-smooth" };
        private static string[] PARAM_COLOR => new string[] { "-c", "-color" };
        private static string[] PARAM_ONLY => new string[] { "-o", "-only" };
        private static string[] PARAM_SPRITE => new string[] { "-s", "-sprite" };

        private static string[] PARAM_FACE => new string[] { "-f", "-face" };

        private static string[] PARAM_SCALE => new string[] { "-sc", "-scale" };

        private static string[] PARAM_MATERIAL => new string[] { "-m", "-material" };
        private static string[] PARAM_LAYER => new string[] { "-l", "-layer" };

        private static string[] PARAM_INTENSITY => new string[] { "-inty", "-intensity" };
        private static string PARAM_XPOS => "-x";
        private static string PARAM_YPOS => "-y";

        new public static void Extend(CommandDatabase database)
        {
            database.AddCommand("show", new Func<string[], IEnumerator>(ShowAll),
                new CommandLayout(StopEffect.ConditionalFinalizer, TargetKind.ActorList, 0, 0,
                    Arg("immediate", PARAM_IMMEDIATE, false)));
            database.AddCommand("hide", new Func<string[], IEnumerator>(ShowAll),
                new CommandLayout(StopEffect.ConditionalFinalizer, TargetKind.ActorList, 0, 0,
                    Arg("immediate", PARAM_IMMEDIATE, false)));
            database.AddCommand("createcharacter", new Action<string[]>(CreateCharacter),
                new CommandLayout(StopEffect.NoCallback, TargetKind.FirstActor, 0, 1,
                    Direct<string>("actor", null),
                    Arg("enabled", PARAM_ENABLE, false),
                    Arg("immediate", PARAM_IMMEDIATE, false)));
            database.AddCommand("movecharacter", new Func<string[], IEnumerator>(MoveCharacter),
                new CommandLayout(StopEffect.ConditionalFinalizer, TargetKind.FirstActor, 0, 1,
                    Direct<string>("actor", null),
                    Arg("x", new[] { PARAM_XPOS }, 0f, "relative UI position"),
                    Arg("y", new[] { PARAM_YPOS }, 0f, "relative UI position"),
                    Arg("speed", PARAM_SPEED, 1f),
                    Arg("smooth", PARAM_SMOOTH, false),
                    Arg("immediate", PARAM_IMMEDIATE, false)));
            database.AddCommand("sort", new Action<string[]>(Sort),
                new CommandLayout(StopEffect.NoCallback, TargetKind.ActorList, 0, 0));
            database.AddCommand("highlight", new Func<string[], IEnumerator>(HighlightAll),
                new CommandLayout(StopEffect.ConditionalFinalizer, TargetKind.ActorList, 0, 0,
                    Arg("immediate", PARAM_IMMEDIATE, false),
                    Arg("only", PARAM_ONLY, false)));
            database.AddCommand("unhighlight", new Func<string[], IEnumerator>(UnHighlightAll),
                new CommandLayout(StopEffect.ConditionalFinalizer, TargetKind.ActorList, 0, 0,
                    Arg("immediate", PARAM_IMMEDIATE, false),
                    Arg("only", PARAM_ONLY, false)));

            database.AddCommand("highlist", new Action<string[]>(highList),
                new CommandLayout(StopEffect.NoCallback, TargetKind.FirstActor, 0, 1,
                    Direct<string>("actor", null)));
            database.AddCommand("unhighlist", new Action<string[]>(UnhighList),
                new CommandLayout(StopEffect.NoCallback, TargetKind.FirstActor, 0, 1,
                    Direct<string>("actor", null)));

            //add cammands to characters
            CommandDatabase baseCommand = database.CreateScope(CommandManager.DATABASE_CHARACTERS_BASE);
            baseCommand.AddCommand("move", new Func<string[], IEnumerator>(MoveCharacter),
                new CommandLayout(StopEffect.ConditionalFinalizer, TargetKind.Receiver, 0, 1,
                    Arg("x", new[] { PARAM_XPOS }, 0f, "relative UI position"),
                    Arg("y", new[] { PARAM_YPOS }, 0f, "relative UI position"),
                    Arg("speed", PARAM_SPEED, 1f),
                    Arg("smooth", PARAM_SMOOTH, false),
                    Arg("immediate", PARAM_IMMEDIATE, false)));
            baseCommand.AddCommand("show", new Func<string[], IEnumerator>(Show),
                new CommandLayout(StopEffect.ConditionalFinalizer, TargetKind.Receiver, 0, 1,
                    Arg("immediate", PARAM_IMMEDIATE, false)));
            baseCommand.AddCommand("hide", new Func<string[], IEnumerator>(Hide),
                new CommandLayout(StopEffect.ConditionalFinalizer, TargetKind.Receiver, 0, 1,
                    Arg("immediate", PARAM_IMMEDIATE, true)));
            baseCommand.AddCommand("setpriority", new Action<string[]>(SetPriority),
                new CommandLayout(StopEffect.NoCallback, TargetKind.Receiver, 0, 2,
                    Direct("priority", 0, 1)));
            baseCommand.AddCommand("setposition", new Action<string[]>(SetPosition),
                new CommandLayout(StopEffect.NoCallback, TargetKind.Receiver, 1, 2,
                    Arg("x", new[] { PARAM_XPOS }, 0f, "relative UI position"),
                    Arg("y", new[] { PARAM_YPOS }, 0f, "relative UI position")));
            baseCommand.AddCommand("setscale", new Action<string[]>(SetScale),
                new CommandLayout(StopEffect.NoCallback, TargetKind.Receiver, 0, 1,
                    Arg("scale", PARAM_SCALE, 0f, "uniform local scale"),
                    Arg("immediate", PARAM_IMMEDIATE, true)));
            baseCommand.AddCommand("setLeft", new Action<string[]>(SetLeft),
                new CommandLayout(StopEffect.NoCallback, TargetKind.Receiver, 0, 1));
            baseCommand.AddCommand("setRight", new Action<string[]>(SetRight),
                new CommandLayout(StopEffect.NoCallback, TargetKind.Receiver, 0, 1));


            baseCommand.AddCommand("setColor", new Func<string[], IEnumerator>(SetColor),
                new CommandLayout(StopEffect.ConditionalFinalizer, TargetKind.Receiver, 1, 2,
                    Arg<string>("color", PARAM_COLOR, null),
                    Arg("speed", PARAM_SPEED, 1f),
                    Arg("immediate", PARAM_IMMEDIATE, true)));
            baseCommand.AddCommand("highlight", new Func<string[], IEnumerator>(Highlight),
                new CommandLayout(StopEffect.ConditionalFinalizer, TargetKind.Receiver, 0, 1,
                    Arg("immediate", PARAM_IMMEDIATE, false)));
            baseCommand.AddCommand("unhighlight", new Func<string[], IEnumerator>(UnHighlight),
                new CommandLayout(StopEffect.ConditionalFinalizer, TargetKind.Receiver, 0, 1,
                    Arg("immediate", PARAM_IMMEDIATE, false)));
            


            //add cammands for sprite character
            CommandDatabase spriteCommand = database.CreateScope(CommandManager.DATABASE_CHARACTERS_SPRITE);
            spriteCommand.AddCommand("setSprite", new Func<string[], IEnumerator>(SetSprite),
                new CommandLayout(StopEffect.ConditionalFinalizer, TargetKind.Receiver, 1, 2,
                    Arg<string>("sprite", PARAM_SPRITE, null),
                    Arg("layer", PARAM_LAYER, 0, "layer index"),
                    Arg("speed", PARAM_SPEED, 0.1f),
                    Arg("immediate", PARAM_IMMEDIATE, true, unlessPreviousFound: true)));
            baseCommand.AddCommand("faceDarken", new Func<string[], IEnumerator>(FaceDarken),
                new CommandLayout(StopEffect.NoCallback, TargetKind.Receiver, 1, 2,
                    Arg<string>("material", PARAM_MATERIAL, null),
                    Arg("layer", PARAM_LAYER, 0, "layer index"),
                    Arg("intensity", PARAM_INTENSITY, 1f),
                    Arg("speed", PARAM_SPEED, 1f)));

        }

        //database commands

        private static void highList(string[] data)
        {
            string characterName = data[0];
            Character character = CharacterManager.instance.GetCharacter(characterName, createIfDoesNotExist: false);

            CharacterHighlighter.Instance.RegisterCharacter(character);
        }

        private static void UnhighList(string[] data)
        {
            string characterName = data[0];
            Character character = CharacterManager.instance.GetCharacter(characterName, createIfDoesNotExist: false);

            CharacterHighlighter.Instance.UnregisterCharacter(character);
        }
        private static void CreateCharacter(string[] data)
        {
            string characterName = data[0];
            bool enable = false;
            bool immediate = false;
            
            var parameters = ConvertDataToParameters(data);
            

            parameters.TryGetValue(new string[] {"-e","-enabled"}, out enable, defaultValue: false);
            parameters.TryGetValue(new string[] {"-i","-immediate"}, out immediate, defaultValue: false);


            Character character = CharacterManager.instance.CreateCharacter(characterName);

            if (!enable)
                return;

            if (immediate)
            {
                character.isVisable = true;
                Debug.Log($"'{character}','{character.isVisable}'");
            }
            else
            {
                character.Show();
            }
        }

        private static void Sort(string[] data)
        {
            CharacterManager.instance.SortChracters(data);
        }

        private static void SetPriority(string[] data)
        {
            string characterName = data[0];
            Character character = CharacterManager.instance.GetCharacter(characterName, createIfDoesNotExist: false);

            int priority;

            if (character == null || data.Length < 2)
            {
                return;
            }

            if (!int.TryParse(data[1], out priority))
            {
                priority = 0;
            }

            character.SetPriority(priority);
        }

        private static void SetScale(string[] data)
        {
            string characterName = data[0];
            Character character = CharacterManager.instance.GetCharacter(characterName, createIfDoesNotExist: false);

            float scaleNumber;
            Vector3 scale;
            bool immediate;

            var parameters = ConvertDataToParameters(data);

            parameters.TryGetValue(PARAM_SCALE, out scaleNumber);
            parameters.TryGetValue(PARAM_IMMEDIATE, out immediate,defaultValue:true);

            scale = new Vector3(scaleNumber, scaleNumber, scaleNumber);

            if (immediate)
            {
                character.SetScale(scale);
            }
            else
            {
                character.MovetoScale(scale);
            }
            
        }

        private static void SetLeft(string[] data)
        {
            string characterName = data[0];
            Character character = CharacterManager.instance.GetCharacter(characterName, createIfDoesNotExist: false);

            //bool faceleft = true;

            character.FaceLeft(immediate:true);


        }


        private static void SetRight(string[] data)
        {
            string characterName = data[0];
            Character character = CharacterManager.instance.GetCharacter(characterName, createIfDoesNotExist: false);

            //bool faceleft = false;
            character.FaceRight(immediate: true);

        }



        private static IEnumerator MoveCharacter(string[] data)
        {
            string characterName = data[0];
            Character character = CharacterManager.instance.GetCharacter(characterName);

            if (character == null)
            {
                yield break;
            }

            float x = 0, y = 0;
            float speed = 1;
            bool smooth = false;
            bool immediate = false;

            var parameters = ConvertDataToParameters(data);

            //try to get the x axis position
            parameters.TryGetValue(PARAM_XPOS, out x);

            //try to get the y axis position
            parameters.TryGetValue(PARAM_YPOS, out y);

            //try to get the speed
            parameters.TryGetValue(PARAM_SPEED, out speed, defaultValue:1);

            //try to get the smoothing
            parameters.TryGetValue(PARAM_SMOOTH, out smooth, defaultValue:false);

            //try to get the immdiate setting of pos
            parameters.TryGetValue(PARAM_IMMEDIATE, out immediate, defaultValue: false);

            Vector2 position = new Vector2(x, y);

            if (immediate)
                character.SetPosition(position);
            else
            {
                CommandManager.instance.AddTerminationActionToCurrentProcess(() => { character?.SetPosition(position); });
                yield return character.MovetoPosition(position, speed, smooth);
            }
                
        }

        private static IEnumerator HighlightAll(string[] data)
        {
            List<Character> characters = new List<Character>();
            bool immediate = false;
            bool handleUnspecifiedCharacters = true;
            List<Character> unSpecifiedCharacters = new List<Character>();

            //add any character specified to be highlighted.
            for(int i = 0; i < data.Length; i++)
            {
                Character character = CharacterManager.instance.GetCharacter(data[i], createIfDoesNotExist: false);
                if(character != null)
                {
                    characters.Add(character);
                }
            }

            if(characters.Count == 0)
            {
                yield break;
            }

            var parameters = ConvertDataToParameters(data);

            parameters.TryGetValue(PARAM_IMMEDIATE, out immediate, defaultValue: false);
            //get the parameter to see if the highlighting is to spefic character
            parameters.TryGetValue(PARAM_ONLY, out handleUnspecifiedCharacters, defaultValue: false);

            //make all the character go through the logic
            foreach(Character character in characters)
            {
                character.Highlight(immediate: immediate); //first immediate is a check if, 
            }

            //if we focus some unspecified characters to use the oppsite highlighted status
            if (handleUnspecifiedCharacters)
            {
                foreach(Character character in CharacterManager.instance.allCharacters)
                {
                    if (characters.Contains(character))
                    {
                        continue;
                    }

                    unSpecifiedCharacters.Add(character);
                    character.UnHighlight(immediate: immediate);
                }
            }

            if (!immediate)
            {
                CommandManager.instance.AddTerminationActionToCurrentProcess(() =>
                {

                    foreach (var character in characters)
                        character.Highlight(immediate: true);

                    if (!handleUnspecifiedCharacters) return;

                    foreach (var character in characters)
                        character.UnHighlight(immediate: true);
                });

                while (characters.Any(c => c.isHighlighting)|| (handleUnspecifiedCharacters && unSpecifiedCharacters.Any(uc => uc.isHighlighting)))
                    yield return null;
            }
        }

        private static IEnumerator UnHighlightAll(string[] data)
        {
            List<Character> characters = new List<Character>();
            bool immediate = false;
            bool handleUnspecifiedCharacters = true;
            List<Character> unSpecifiedCharacters = new List<Character>();

            //add any character specified to be highlighted.
            for (int i = 0; i < data.Length; i++)
            {
                Character character = CharacterManager.instance.GetCharacter(data[i], createIfDoesNotExist: false);
                if (character != null)
                {
                    characters.Add(character);
                }
            }

            if (characters.Count == 0)
            {
                yield break;
            }

            var parameters = ConvertDataToParameters(data);

            parameters.TryGetValue(PARAM_IMMEDIATE, out immediate, defaultValue: false);
            //get the parameter to see if the highlighting is to spefic character
            parameters.TryGetValue(PARAM_ONLY, out handleUnspecifiedCharacters, defaultValue: false);

            //make all the character go through the logic
            foreach (Character character in characters)
            {
                character.UnHighlight(immediate: immediate); //first immediate is a check if, 
            }

            //if we focus some unspecified characters to use the oppsite highlighted status
            if (handleUnspecifiedCharacters)
            {
                foreach (Character character in CharacterManager.instance.allCharacters)
                {
                    if (characters.Contains(character))
                    {
                        continue;
                    }

                    unSpecifiedCharacters.Add(character);
                    character.Highlight(immediate: immediate);
                }
            }

            if (!immediate)
            {
                CommandManager.instance.AddTerminationActionToCurrentProcess(() =>
                {

                    foreach (var character in characters)
                        character.UnHighlight(immediate: true);

                    if (!handleUnspecifiedCharacters) return;

                    foreach (var character in characters)
                        character.Highlight(immediate: true);
                });

                while (characters.Any(c => c.isUnHighlighting) || (handleUnspecifiedCharacters && unSpecifiedCharacters.Any(uc => uc.isUnHighlighting)))
                yield return null;
            }
        }

        public static void SetPosition(string[] data)
        {
            Character character = CharacterManager.instance.GetCharacter(data[0], createIfDoesNotExist: false);
            float x=0, y =0;

            if(character == null || data.Length < 2)
                return;

            var parameters = ConvertDataToParameters(data, 1);
            parameters.TryGetValue(PARAM_XPOS, out x, defaultValue: 0);
            parameters.TryGetValue(PARAM_YPOS, out y, defaultValue: 0);

            character.SetPosition(new Vector2(x,y));
        }

        //base commands

        private static IEnumerator ShowAll(string[] data)
        {
            List<Character> characters = new List<Character>();
            bool immediate = false;

            foreach (string s in data)
            {
                Character character = CharacterManager.instance.GetCharacter(s, createIfDoesNotExist: false);
                if(character != null)
                {
                    characters.Add(character);
                }
            }

            if (characters.Count == 0)
            {
                yield break;
            }

            // Convert the data array to a parameter Container
            var parameters = ConvertDataToParameters(data);

            parameters.TryGetValue(new string[] {"-i","-immediate"}, out immediate, defaultValue: false);

            //call the logic on all the characters
            foreach(Character character in characters)
            {
                if (immediate)
                {
                    character.isVisable = true;
                }
                else
                {
                    CommandManager.instance.AddTerminationActionToCurrentProcess(() => { if (character != null) character.isVisable = true; });
                    character.Show();
                }
            }

            if (!immediate)
            {

                while(characters.Any(C => C.isRevealing))
                {
                    yield return null;
                }
            }
        }

        private static IEnumerator HideAll(string[] data)
        {
            List<Character> characters = new List<Character>();
            bool immediate = false;

            foreach (string s in data)
            {
                Character character = CharacterManager.instance.GetCharacter(s, createIfDoesNotExist: false);
                if (character != null)
                {
                    characters.Add(character);
                }
            }

            if (characters.Count == 0)
            {
                yield break;
            }

            // Convert the data array to a parameter Container
            var parameters = ConvertDataToParameters(data);

            parameters.TryGetValue(new string[] { "-i", "-immediate" }, out immediate, defaultValue: false);

            //call the logic on all the characters
            foreach (Character character in characters)
            {
                if (immediate)
                {
                    character.isVisable = false;
                }
                else
                {
                    CommandManager.instance.AddTerminationActionToCurrentProcess(() => { if (character != null) character.isVisable = false; });
                    character.Hide();
                }
            }

            if (!immediate)
            {
                while (characters.Any(C => C.isHiding))
                {
                    yield return null;
                }
            }
        }

        private static IEnumerator Show(string[] data)
        {
            string characterName = data[0];
            Character character = CharacterManager.instance.GetCharacter(characterName);

            if (character == null)
            {
                yield break;
            }

            bool immediate = false;
           // float speed = 1;

            var parameters = ConvertDataToParameters(data);

            parameters.TryGetValue(PARAM_IMMEDIATE, out immediate, defaultValue: false);

            if (immediate)
            {
                character.isVisable = true;
            }
            else
            {
                CommandManager.instance.AddTerminationActionToCurrentProcess(() => { if (character != null) character.isVisable = true; });

                yield return character.Show();
            }
        }

        private static IEnumerator Hide(string[] data)
        {
            string characterName = data[0];
            Character character = CharacterManager.instance.GetCharacter(characterName);

            if (character == null)
            {
                yield break;
            }

            bool immediate = false;
            // float speed = 1;

            var parameters = ConvertDataToParameters(data);

            parameters.TryGetValue(PARAM_IMMEDIATE, out immediate, defaultValue: true);

            if (immediate)
            {
                character.isVisable = false;
            }
            else
            {
                CommandManager.instance.AddTerminationActionToCurrentProcess(() => { if (character != null) character.isVisable = false; });

                yield return character.Hide();
            }
        }

        private static IEnumerator SetColor(string[] data)
        {
            string characterName = data[0];
            Character character = CharacterManager.instance.GetCharacter(characterName, createIfDoesNotExist:false);

            string colorName;
            float speed;
            bool immediate;
            if (character == null || data.Length<2)
            {
                yield break;
            }

            var parameters = ConvertDataToParameters(data, startingIndex:1);

            //try to get the color name
            parameters.TryGetValue(PARAM_COLOR, out colorName);

            //try to get the speed
            parameters.TryGetValue(PARAM_SPEED, out speed, defaultValue: 1);

            //try to get if the seting is immediate or not
            parameters.TryGetValue(PARAM_IMMEDIATE, out immediate, defaultValue: true);

            //get color from name
            Color color = Color.white;
            color = color.GetColorFromName(colorName);

            if (immediate)
            {
                character.SetColor(color);
            }
            else
            {
                CommandManager.instance.AddTerminationActionToCurrentProcess(() => { character?.SetColor(color); });
                character.TransitionColor(color, speed);
            }

            yield break;

        }
        
        private static IEnumerator Highlight(string[] data)
        {
            string characterName = data[0];
            Character character = CharacterManager.instance.GetCharacter(characterName, createIfDoesNotExist: false);

            
            bool immediate;

            if (character == null)
            {
                yield break;
            }

            var parameters = ConvertDataToParameters(data, startingIndex: 0);
            //garb the immediate or not
            parameters.TryGetValue(PARAM_IMMEDIATE, out immediate, defaultValue: false);

            if (immediate)
            {
                character.Highlight(immediate: true);
            }
            else
            {
                CommandManager.instance.AddTerminationActionToCurrentProcess(() => { character?.Highlight(immediate: true); });
                yield return character.Highlight();
            }
        }

        private static IEnumerator UnHighlight(string[] data)
        {
            string characterName = data[0];
            Character character = CharacterManager.instance.GetCharacter(characterName, createIfDoesNotExist: false);


            bool immediate;

            if (character == null)
            {
                yield break;
            }

            var parameters = ConvertDataToParameters(data, startingIndex: 0);
            //garb the immediate or not
            parameters.TryGetValue(PARAM_IMMEDIATE, out immediate, defaultValue: false);

            if (immediate)
            {
                character.UnHighlight(immediate: true);
            }
            else
            {
                CommandManager.instance.AddTerminationActionToCurrentProcess(() => { character?.UnHighlight(immediate: true); });
                yield return character.UnHighlight();
            }
        }

        private static IEnumerator FaceDarken(string[] data)
        {
            //format SetSprite(character sprite)

            Character_Sprite character = CharacterManager.instance.GetCharacter(data[0], createIfDoesNotExist: false) as Character_Sprite;
            int layer = 0;
            string materialName;
            float intensity;
            float speed;

            if (character == null || data.Length < 2)
            {
                yield break;
            }

            //grab the extra parameters
            var parameters = ConvertDataToParameters(data, startingIndex: 1);

            parameters.TryGetValue(PARAM_MATERIAL, out materialName);
            parameters.TryGetValue(PARAM_LAYER, out layer, defaultValue: 0);
            parameters.TryGetValue(PARAM_INTENSITY, out intensity, defaultValue: 1);


            bool specifiedSpeed = parameters.TryGetValue(PARAM_SPEED, out speed, defaultValue: 1f);

           

            //run the logic
            Material material = character.GetMaterial(materialName);

            if (material == null)
            {
                Debug.LogError($"'{material}' is null");
                yield break;
            }

           
            //如果将来要做但layer的material changes 从这里改
            
            character.SetMaterial(material, 0);
            character.SetMaterial(material, 1);

            //以上是设置好所有的material


            DarkenFaceController.instance.FadeToIntensity(intensity, fadeSpeed: speed);
            yield return null;

        }

        //spriteCommand
        private static IEnumerator SetSprite(string[] data)
        {
            //format SetSprite(character sprite)

            Character_Sprite character = CharacterManager.instance.GetCharacter(data[0], createIfDoesNotExist: false) as Character_Sprite;
            int layer = 0;
            string spriteName;
            bool immediate = false;
            float speed;

            if(character == null || data.Length < 2)
            {
                yield break;
            }

            //grab the extra parameters
            var parameters = ConvertDataToParameters(data, startingIndex: 1);

            parameters.TryGetValue(PARAM_SPRITE, out spriteName);
            parameters.TryGetValue(PARAM_LAYER, out layer, defaultValue: 0);
            

            bool specifiedSpeed = parameters.TryGetValue(PARAM_SPEED, out speed, defaultValue: 0.1f);

            if (!specifiedSpeed)
            {
                parameters.TryGetValue(PARAM_IMMEDIATE, out immediate, defaultValue: true);
            }

            //run the logic
            Sprite sprite = character.GetSprite(spriteName);

            if(sprite == null)
            {
                Debug.LogError($"'{sprite}' is null");
                yield break;
            }

            if (immediate)
            {
                character.SetSprite(sprite, layer);
            }
            else
            {
                CommandManager.instance.AddTerminationActionToCurrentProcess(() => {character?.SetSprite(sprite, layer); });
                yield return character.TransitionSpreite(sprite, layer, speed);
            }
        }


    }
}