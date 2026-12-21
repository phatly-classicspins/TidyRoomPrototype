using System;
using System.Collections.Generic;

namespace Game.Editor
{
    /// <summary>Which placeholder silhouette stands in for each item type of levels 1-40.</summary>
    public static class TypeShapes
    {
        private const string Table = @"
clock: Alarm Clock, Table Clock, Compass, Watch
jar: Face Cream, Jar, Candy Jar, Glue, Salt Shaker, Fish Food, Paint Jar, Sugar Jar, Teapot
carton: Tissue Box, Bread Box, Snacks, Diaper, Nail Box, Cardboard Box, Cereal Box, Juice Box, Milk Carton
mask: Sleep Mask, Party Mask, Face Mask
clip: Hair Clip, Nail Clipper, Carabiner, Stapler, Mouse Trap, Earbuds, Paper Clip
key: Key, Keychain, Opener, Dog Bone
candle: Candle, Birthday Candle, Baby Formula, Dynamite
bottle: Shampoo, Bottled Drink, Sauce, Water Bottle, Thermos, Nail Polish, Cooking Oil, Essential Oil, Milk Jug
spray: Perfume, Spray Bottle, Soap
tube: Toothpaste, Paint Tube, Lipstick, Flashlight
mirror: Mirror, Magnifier
book: Book, Notebook, Sketchbook, Board Game, Puzzle, Comic, File Folder, Magazine
phone: Phone, Calculator, Remote, Clipboard, Tablet
flower: Flower, Pinwheel
skirt: Skirt, Apron, Bib
blanket: Blanket, Poster
towel: Towel, Cleaning Cloth, Scarf, Fabric Roll, Scrap Paper, Napkin, Yoga Mat
tee: T-Shirt, Shirt, Jacket, Knitwear, Baby Outfits, Clothes, Bathrobe
pants: Trousers
glasses: Eyeglasses, Sunglasses, 3D Glasses, Binoculars, VR Headset
pillow: Pillow, Cushion, Pet Bed
basket: Basket, Bucket, Paint Bucket
bin: Trash Bin, Charcoal Bag, Soil Bag
lamp: Bedside Lamp, Table Lamp, Bird Cage
frame: Photo Frame, Easel, Kitchen Scale, Canvas
hanger: Hanger
brush: Toothbrush, Makeup Brush, Brushes and Brooms, Paint Roller, Cooking Spoon, Shaving Tool, Comb and Hairbrush, Garden Trowel, Paintbrush, Scoop
pen: Pen, Colored Pencil, Crayon, Screwdriver, Dart, Cotton Swab, Marker
cue: Pool Cue, Chopsticks, Rolling Pin, Ruler, Shoehorn, Candy Cane, Rake
cup: Paper Cup, Toothbrush Cup, Dessert Cup, Popcorn, Desk Organizer, Instant Noodles, Trophy
mug: Mug, Tea, Watering Can
glass: Glass, Glasses, Milkshake
plate: Plate, Tray, Sushi, Desserts, Nachos, Palette
bowl: Bowl, Baking Dish, Pet Bowl
pan: Frying Pan
bag: Handbag, Shopping Bag, Tote Bag, Backpack, Belt Bag, Money Bag
case: Suitcase, Toolbox, Lunchbox, Duffle Bag, Pencil Case, Cooler, Briefcase
hat: Hat, Cap, Footstool, Hard Hat, Sports Helmet
cone: Party Hat, Bell, Ice Cream, Ice Cream Cone
shoe: Boots, House Slipper, Bike Seat, Flip-Flop, Ice Skate, Roller Skate, Sneaker
ball: Beach Ball, Globe, Fruit, Cookie, Eggs, Ball, Cat Toy
hammer: Hammer, Ink Stamp
drill: Drill, Hair Styler, Hand Vacuum, Grinder
scissors: Scissors, Hair Scissors, Pliers, Pruning Shears
saw: Saw
wedge: Cake Slice, Sandwich
ring: Donut, Onion Rings, Toilet Paper, Dartboard, Frisbee, Scrunchie, Tape Measure, Film Reel, Button, Hula Hoop, Medal, Tape
bun: Burger, Macaron
roll: Hot Dog, Bread, Croissant, Dumbbell, Skateboard
card: Credit Card, Playing Cards, Ticket, Wallet, Chocolate, Envelope, Price Tag, Seed Packet
tile: Dice, Building Block, Puzzle Cube, Domino, Eraser, Sharpener, Battery, Game Cartridge, Gold Bar, Marshmallow, Massage Stone, Waffle
car: Toy Vehicle, Rocking Horse
racket: Racket
umbrella: Umbrella, Hand Fan
guitar: String Instrument
horn: Trumpet, Party Horn, Gramophone, Tobacco Pipe
balloon: Balloon
gift: Gift Box, Jack-In-The-Box, Bird House, Candy Box
fries: French Fries
pop: Lollipop, Rattle, Maraca, Cotton Candy, Microphone, Popsicle
plant: Potted Plant, Vase, Vegetable, Cactus, Flower Pot
chair: Folding Chair, Potty
ladder: Ladder, Tripod
can: Soda Can, Speaker, Cookie Cutter, Pet Food Can, Whistle
machine: Card Machine, Microwave, Toaster, Laptop, Electronics, Movie Camera, Clapperboard, Neon Sign, Harmonica, Abacus, Camera, Projector
robot: Plush Toy, Figurine, Pinata, Garden Gnome, Gummy Bear, Piggy Bank, Robot Toy
bow: Bow Tie, Jewelry, Game Controller, Ribbon
tie: Tie
glove: Glove, Oven Mitt, Rubber Glove, Hot Water Bottle, Swimsuit, Dress, Sports Glove
sock: Socks
kite: Kite
crown: Crown, Headlamp
coil: Rope, Jump Rope, Belt, Charger, Pretzel, Tambourine, Garden Hose, Leash, Pet Collar
bulb: Light Bulb, Padlock
magnet: Magnet, Horseshoe, Headphones
plane: Paper Plane, Drone
pie: Pie, Cake Stand, Muffin, Cupcake
pin: Bowling Pin, Chess Piece, Blender, Mixer, Bike Pump, Gumball Machine, Molecule Model, Cutlery
snack: Snack Bag, Chips, Coffee Bag";

        private static readonly Dictionary<string, string> ByType = Parse();

        public static string For(string type) =>
            ByType.TryGetValue(type, out var shape) ? shape : throw new KeyNotFoundException($"No shape for '{type}'.");

        private static Dictionary<string, string> Parse()
        {
            var result = new Dictionary<string, string>();
            foreach (var line in Table.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var at = line.IndexOf(':');
                foreach (var type in line.Substring(at + 1).Split(','))
                    result.Add(type.Trim(), line.Substring(0, at));
            }

            return result;
        }
    }
}
